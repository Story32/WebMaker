using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using WebMaker.Api.Services.Sources;

namespace WebMaker.Api.Services.Financials;

public record FinancialResult(ParsedFinancials Data, string SourceUrl);

/// <summary>
/// Henter seneste offentliggjorte årsrapport fra Erhvervsstyrelsen (distribution.virk.dk/offentliggoerelser)
/// og udtrækker bruttofortjeneste, omsætning, resultat, egenkapital og ansatte.
/// Bemærk: Enkeltmandsvirksomheder aflægger ikke offentlige regnskaber – der findes kun tal for ApS/A/S mv.
/// </summary>
public class FinancialsClient
{
    private readonly HttpClient _http;
    private readonly CvrOptions _opt;
    private readonly ILogger<FinancialsClient> _log;

    public FinancialsClient(HttpClient http, IOptions<WebMakerOptions> opt, ILogger<FinancialsClient> log)
    {
        _http = http;
        _opt = opt.Value.Cvr;
        _log = log;
        _http.Timeout = TimeSpan.FromSeconds(45);
        if (_opt.HasSystemToSystem)
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_opt.Username}:{_opt.Password}")));
    }

    public async Task<FinancialResult?> GetLatestAsync(string cvr, CancellationToken ct = default)
    {
        if (!long.TryParse(cvr, out var cvrNum)) return null;
        var body = new JsonObject
        {
            ["size"] = 5,
            ["query"] = new JsonObject
            {
                ["bool"] = new JsonObject
                {
                    ["must"] = new JsonArray(
                        new JsonObject { ["term"] = new JsonObject { ["cvrNummer"] = cvrNum } },
                        new JsonObject { ["term"] = new JsonObject { ["offentliggoerelsestype"] = "regnskab" } })
                }
            },
            ["sort"] = new JsonArray(new JsonObject { ["offentliggoerelsesTidspunkt"] = new JsonObject { ["order"] = "desc" } })
        };
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{_opt.BaseUrl.TrimEnd('/')}/offentliggoerelser/_search")
        { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
        using var res = await _http.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode)
        {
            _log.LogWarning("Offentliggørelser svarede {Status} for {Cvr}", (int)res.StatusCode, cvr);
            return null;
        }
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));

        foreach (var hit in doc.RootElement.GetProperty("hits").GetProperty("hits").EnumerateArray())
        {
            var src = hit.GetProperty("_source");
            if (!src.TryGetProperty("dokumenter", out var docs)) continue;
            var candidates = docs.EnumerateArray()
                .Select(d => new { Url = d.Str("dokumentUrl"), Mime = d.Str("dokumentMimeType") ?? "", Type = d.Str("dokumentType") ?? "" })
                .Where(d => d.Url != null && (d.Mime.Contains("xml") || d.Mime.Contains("xhtml")))
                .OrderByDescending(d => d.Type == "AARSRAPPORT")
                .ThenByDescending(d => d.Mime == "application/xml")
                .ToList();
            foreach (var c in candidates)
            {
                try
                {
                    var xml = await _http.GetStringAsync(c.Url, ct);
                    var parsed = XbrlParser.Parse(xml);
                    if (parsed != null && (parsed.GrossProfit != null || parsed.Revenue != null || parsed.NetProfit != null))
                        return new FinancialResult(parsed, c.Url!);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _log.LogInformation(ex, "Kunne ikke læse regnskab {Url}", c.Url);
                }
            }
        }
        return null;
    }
}
