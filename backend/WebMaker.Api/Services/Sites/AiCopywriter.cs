using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using WebMaker.Api.Data;
using WebMaker.Api.Services.Categories;

namespace WebMaker.Api.Services.Sites;

public class AiCopy
{
    public string? HeroTitle { get; set; }
    public string? HeroSubtitle { get; set; }
    public string? About { get; set; }
    public List<string>? Usps { get; set; }
    public List<SiteServiceItem>? Services { get; set; }
    public string? SeoDescription { get; set; }
}

/// <summary>Valgfri AI-tekster via Anthropic API. Uden API-nøgle bruges branche-skabelonerne.</summary>
public class AiCopywriter
{
    private readonly HttpClient _http;
    private readonly AiOptions _opt;
    private readonly ILogger<AiCopywriter> _log;

    public AiCopywriter(HttpClient http, IOptions<WebMakerOptions> opt, ILogger<AiCopywriter> log)
    {
        _http = http;
        _opt = opt.Value.Ai;
        _log = log;
        _http.Timeout = TimeSpan.FromSeconds(60);
    }

    public bool Enabled => _opt.Enabled;

    public async Task<AiCopy?> WriteAsync(Business b, CategoryDef cat, string? instruction = null, CancellationToken ct = default)
    {
        if (!Enabled) return null;
        var facts = new StringBuilder();
        facts.AppendLine($"Navn: {CategoryCatalog.DisplayName(b.Name)}");
        facts.AppendLine($"Branche: {b.IndustryText ?? cat.Label}");
        if (b.City != null) facts.AppendLine($"By: {b.City}");
        if (b.Street != null) facts.AppendLine($"Adresse: {b.Street}, {b.PostalCode} {b.City}");
        if (b.StartDate != null) facts.AppendLine($"Etableret: {b.StartDate:yyyy}");
        if (b.Employees != null) facts.AppendLine($"Ansatte: ca. {b.Employees}");
        if (b.OpeningHours != null) facts.AppendLine($"Åbningstider: {b.OpeningHours}");

        var extra = string.IsNullOrWhiteSpace(instruction) ? "" : "Ekstra ønske fra sælger: " + instruction;
        var prompt = $$"""
            Du skriver tekster til en enkel, professionel hjemmeside for en lille dansk virksomhed.
            Skriv på naturligt, varmt og konkret dansk. Ingen overdrivelser, ingen opdigtede fakta (fx priser, årstal, certificeringer eller anmeldelser), og ingen engelske buzzwords.
            Brug kun fakta herunder; resten skal være generelt sandt for branchen.

            {{facts}}
            {{extra}}

            Svar KUN med JSON i dette format:
            {"heroTitle": "kort overskrift, max 8 ord", "heroSubtitle": "1-2 sætninger", "about": "2 korte afsnit adskilt af en tom linje", "usps": ["3-4 korte salgsargumenter, max 5 ord hver"], "services": [{"name": "...", "description": "max 12 ord"}], "seoDescription": "max 155 tegn"}
            Lav 4-6 services, der passer til branchen.
            """;

        var body = new JsonObject
        {
            ["model"] = _opt.Model,
            ["max_tokens"] = 1200,
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = prompt })
        };
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.anthropic.com/v1/messages")
            { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
            req.Headers.Add("x-api-key", _opt.AnthropicApiKey);
            req.Headers.Add("anthropic-version", "2023-06-01");
            using var res = await _http.SendAsync(req, ct);
            var json = await res.Content.ReadAsStringAsync(ct);
            if (!res.IsSuccessStatusCode) { _log.LogWarning("AI svarede {Status}: {Body}", (int)res.StatusCode, json); return null; }
            using var doc = JsonDocument.Parse(json);
            var text = string.Concat(doc.RootElement.GetProperty("content").EnumerateArray()
                .Where(c => c.GetProperty("type").GetString() == "text").Select(c => c.GetProperty("text").GetString()));
            var start = text.IndexOf('{');
            var end = text.LastIndexOf('}');
            if (start < 0 || end <= start) return null;
            return JsonSerializer.Deserialize<AiCopy>(text[start..(end + 1)], new JsonSerializerOptions(JsonSerializerDefaults.Web));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogWarning(ex, "AI-tekst fejlede – bruger skabelon");
            return null;
        }
    }
}
