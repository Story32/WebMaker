using System.Text.Json;
using Microsoft.Extensions.Options;
using WebMaker.Api.Services.Categories;

namespace WebMaker.Api.Services.Sources;

/// <summary>
/// cvrapi.dk – gratis opslag af enkelt-virksomheder (navn eller CVR) uden login.
/// Begrænset antal opslag pr. dag, så den bruges til berigelse og til "lav website til ..." når virksomheden ikke findes i databasen.
/// </summary>
public class CvrApiDkClient
{
    private readonly HttpClient _http;

    public CvrApiDkClient(HttpClient http, IOptions<WebMakerOptions> opt)
    {
        _http = http;
        _http.Timeout = TimeSpan.FromSeconds(15);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(opt.Value.Cvr.CvrApiUserAgent.Replace("–", "-"));
    }

    public async Task<RawBusiness?> SearchAsync(string nameOrCvr, CancellationToken ct = default)
    {
        var url = $"https://cvrapi.dk/api?search={Uri.EscapeDataString(nameOrCvr)}&country=dk";
        using var res = await _http.GetAsync(url, ct);
        var json = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode) return null;
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        if (r.TryGetProperty("error", out _)) return null;
        return Map(r);
    }

    public static RawBusiness? Map(JsonElement r)
    {
        var name = r.Str("name");
        if (string.IsNullOrWhiteSpace(name)) return null;
        var code = r.Str("industrycode");
        var rb = new RawBusiness
        {
            Source = "cvrapi",
            Cvr = r.Str("vat"),
            SourceId = r.Str("vat"),
            Name = CvrClient.Titleize(name),
            Street = r.Str("address"),
            PostalCode = r.Str("zipcode"),
            City = r.Str("city"),
            Phone = ContactNormalizer.Phone(r.Str("phone")),
            Email = r.Str("email"),
            IndustryCode = code,
            IndustryText = r.Str("industrydesc"),
            Category = CategoryCatalog.FromIndustryCode(code).Key,
            CompanyForm = r.Str("companydesc"),
            AdProtected = r.TryGetProperty("protected", out var p) && p.ValueKind == JsonValueKind.True,
            IsActive = string.IsNullOrEmpty(r.Str("enddate")),
            EmployeesInterval = r.Str("employees"),
        };
        rb.Employees = CvrClient.EmployeesFromInterval(rb.EmployeesInterval);
        var sd = r.Str("startdate");
        if (sd != null && DateTime.TryParseExact(sd.Replace(" ", ""), new[] { "dd/MM-yyyy", "dd/MM/yyyy", "yyyy-MM-dd" },
                System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d))
            rb.StartDate = d;
        return rb;
    }
}
