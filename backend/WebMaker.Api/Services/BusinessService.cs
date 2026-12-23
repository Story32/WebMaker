using Microsoft.EntityFrameworkCore;
using WebMaker.Api.Data;
using WebMaker.Api.Services.Categories;
using WebMaker.Api.Services.Financials;
using WebMaker.Api.Services.Pricing;
using WebMaker.Api.Services.Sources;
using WebMaker.Api.Services.WebsiteCheck;

namespace WebMaker.Api.Services;

public class BusinessService
{
    private readonly AppDbContext _db;
    private readonly PriceEstimator _pricing;
    private readonly WebsiteChecker _checker;
    private readonly FinancialsClient _financials;
    private readonly CvrClient _cvr;
    private readonly CvrApiDkClient _cvrApi;
    private readonly LeadExclusion _exclusion;

    public BusinessService(AppDbContext db, PriceEstimator pricing, WebsiteChecker checker, FinancialsClient financials, CvrClient cvr, CvrApiDkClient cvrApi, LeadExclusion exclusion)
    {
        _exclusion = exclusion;
        _db = db;
        _pricing = pricing;
        _checker = checker;
        _financials = financials;
        _cvr = cvr;
        _cvrApi = cvrApi;
    }

    public void Recompute(Business b)
    {
        b.Region = Regions.RegionCatalog.Resolve(b.Municipality, b.PostalCode) ?? b.Region;
        // Kvalificering: foreninger, myndigheder o.l. frasorteres (reglerne er konfigurerbare)
        b.ExcludedReason = _exclusion.Evaluate(b);
        var est = _pricing.Estimate(b);
        b.LeadScore = est.LeadScore;
        b.SuggestedSetupPrice = est.SetupRecommended;
        b.SuggestedMonthlyPrice = est.Monthly;
        if (b.AdProtected && b.PipelineStatus == PipelineStatus.New) b.PipelineStatus = PipelineStatus.DoNotContact;
        b.UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Finder eksisterende virksomhed (CVR, kilde-id eller navn+postnr) og fletter data ind. Returnerer (virksomhed, nyoprettet).</summary>
    public async Task<(Business Business, bool Created)> UpsertAsync(RawBusiness r, CancellationToken ct = default)
    {
        Business? b = null;
        if (!string.IsNullOrEmpty(r.Cvr))
        {
            var q = _db.Businesses.Where(x => x.Cvr == r.Cvr);
            b = !string.IsNullOrEmpty(r.PNumber)
                ? await q.FirstOrDefaultAsync(x => x.PNumber == r.PNumber || x.PNumber == null, ct)
                : await q.FirstOrDefaultAsync(ct);
        }
        if (b == null && !string.IsNullOrEmpty(r.SourceId))
            b = await _db.Businesses.FirstOrDefaultAsync(x => x.Source == r.Source && x.SourceId == r.SourceId, ct);
        if (b == null && !string.IsNullOrEmpty(r.PostalCode))
        {
            var name = r.Name.Trim();
            var candidates = await _db.Businesses.Where(x => x.PostalCode == r.PostalCode && x.Name == name).ToListAsync(ct);
            b = candidates.FirstOrDefault();
        }

        var created = b == null;
        b ??= new Business { Source = r.Source, SourceId = r.SourceId, Name = r.Name.Trim() };

        // Udfyld kun tomme felter – overskriv aldrig dit eget CRM-arbejde
        b.Cvr ??= r.Cvr;
        b.PNumber ??= r.PNumber;
        b.CompanyForm ??= r.CompanyForm;
        b.StartDate ??= r.StartDate;
        if (r.IsActive.HasValue) b.IsActive = r.IsActive.Value;
        b.IndustryCode ??= r.IndustryCode;
        b.IndustryText ??= r.IndustryText;
        if ((b.Category == "generic" || created) && !string.IsNullOrEmpty(r.Category) && r.Category != "generic") b.Category = r.Category;
        if (b.Category == "generic") b.Category = CategoryCatalog.FromText(b.Name).Key;
        b.Street ??= r.Street;
        b.PostalCode ??= r.PostalCode;
        b.City ??= r.City;
        b.Municipality ??= r.Municipality;
        if (b.Latitude == null && r.Latitude != null && r.Longitude != null)
        {
            b.Latitude = r.Latitude;
            b.Longitude = r.Longitude;
            b.GeocodeNote = "Kilde";
            b.GeocodedAt = DateTime.UtcNow;
        }
        b.Phone ??= r.Phone;
        b.Email ??= r.Email;
        if (b.Website == null && r.Website != null && !ContactNormalizer.IsSocial(r.Website)) { b.Website = r.Website; b.WebsiteStatus = WebsiteStatus.NotChecked; }
        b.FacebookUrl ??= r.FacebookUrl;
        b.InstagramUrl ??= r.InstagramUrl;
        b.OpeningHours ??= r.OpeningHours;
        if (r.AdProtected == true) b.AdProtected = true;
        b.Employees ??= r.Employees;
        b.EmployeesInterval ??= r.EmployeesInterval;

        Recompute(b);
        if (created) _db.Businesses.Add(b);
        return (b, created);
    }

    public async Task<Business> CheckWebsiteAsync(Business b, CancellationToken ct = default)
    {
        var r = await _checker.CheckAsync(b, ct);
        ApplyWebsiteResult(b, r);
        return b;
    }

    /// <summary>Gemmer resultatet på virksomheden og dokumentationen som et <see cref="WebsiteCheckRun"/>.</summary>
    public void ApplyWebsiteResult(Business b, WebsiteCheckResult r)
    {
        // Godkendt CVR-match: faktisk branche og selskabsform (CVR vinder over fx OpenStreetMap-kategorien)
        if (r.CvrRecord is { } c)
        {
            b.Cvr ??= c.Cvr;
            b.CompanyForm ??= c.CompanyForm;
            b.StartDate ??= c.StartDate;
            if (!string.IsNullOrEmpty(c.IndustryCode)) { b.IndustryCode = c.IndustryCode; b.IndustryText = c.IndustryText ?? b.IndustryText; }
            if (!string.IsNullOrEmpty(c.Category) && c.Category != "generic" && c.Category != b.Category)
            {
                Log(b, ActivityType.Enrichment, $"Branche rettet efter CVR: {b.Category} → {c.Category} ({c.IndustryText})");
                b.Category = c.Category;
            }
            if (c.AdProtected == true) b.AdProtected = true;
            b.Employees ??= c.Employees;
            b.EmployeesInterval ??= c.EmployeesInterval;
        }

        b.WebsiteStatus = r.Status;
        b.WebsiteCheckNote = r.Note.Length > 500 ? r.Note[..497] + "..." : r.Note;
        b.WebsiteCheckedAt = DateTime.UtcNow;
        b.WebsiteMatchScore = r.Score;
        // Kun en verificeret hjemmeside gemmes som virksomhedens – et muligt fund står i dokumentationen
        if (r.Status == WebsiteStatus.WebsiteFound && r.Url != null) b.Website = r.Url;
        foreach (var p in r.Evidence.SocialProfiles)
        {
            var host = UrlClassifier.Host(p) ?? "";
            if (b.FacebookUrl == null && (host.EndsWith("facebook.com") || host == "fb.com")) b.FacebookUrl = p;
            else if (b.InstagramUrl == null && host.EndsWith("instagram.com")) b.InstagramUrl = p;
        }

        _db.WebsiteCheckRuns.Add(new WebsiteCheckRun
        {
            BusinessId = b.Id,
            Business = b,
            CheckedAt = b.WebsiteCheckedAt.Value,
            Status = r.Status,
            Url = r.Url is { Length: > 400 } u ? u[..400] : r.Url,
            MatchScore = r.Score,
            Reason = r.Note.Length > 1000 ? r.Note[..1000] : r.Note,
            WebSearch = r.Evidence.WebSearch,
            DurationMs = r.DurationMs,
            EvidenceJson = System.Text.Json.JsonSerializer.Serialize(r.Evidence, EvidenceJson),
        });
        Recompute(b);
    }

    public static readonly System.Text.Json.JsonSerializerOptions EvidenceJson = new(System.Text.Json.JsonSerializerDefaults.Web);

    public async Task<bool> FetchFinancialsAsync(Business b, CancellationToken ct = default)
    {
        b.FinancialsCheckedAt = DateTime.UtcNow;
        if (string.IsNullOrEmpty(b.Cvr)) return false;
        var res = await _financials.GetLatestAsync(b.Cvr, ct);
        if (res == null) return false;
        var d = res.Data;
        var year = d.Year ?? DateTime.UtcNow.Year - 1;
        var existing = await _db.FinancialReports.FirstOrDefaultAsync(x => x.BusinessId == b.Id && x.Year == year, ct);
        if (existing == null)
        {
            existing = new FinancialReport { BusinessId = b.Id, Year = year };
            _db.FinancialReports.Add(existing);
        }
        existing.PeriodStart = d.PeriodStart;
        existing.PeriodEnd = d.PeriodEnd;
        existing.Revenue = d.Revenue;
        existing.GrossProfit = d.GrossProfit;
        existing.NetProfit = d.NetProfit;
        existing.Equity = d.Equity;
        existing.Employees = d.Employees;
        existing.SourceUrl = res.SourceUrl;

        if (b.FinancialYear == null || year >= b.FinancialYear)
        {
            b.FinancialYear = year;
            b.Revenue = d.Revenue;
            b.GrossProfit = d.GrossProfit;
            b.NetProfit = d.NetProfit;
            b.Equity = d.Equity;
            if (d.Employees.HasValue && b.Employees == null) b.Employees = d.Employees;
        }
        Recompute(b);
        return true;
    }

    /// <summary>Beriger med CVR-data (System-til-system hvis muligt, ellers cvrapi.dk).</summary>
    public async Task<bool> EnrichAsync(Business b, CancellationToken ct = default)
    {
        RawBusiness? r = null;
        if (!string.IsNullOrEmpty(b.Cvr) && _cvr.IsConfigured) r = await _cvr.GetByCvrAsync(b.Cvr, ct);
        r ??= await _cvrApi.SearchAsync(b.Cvr ?? $"{b.Name} {b.City}".Trim(), ct);
        if (r == null) return false;
        // Hvis vi søgte på navn, accepter kun hvis postnummer matcher (eller vi intet postnummer har)
        if (b.Cvr == null && b.PostalCode != null && r.PostalCode != null && r.PostalCode != b.PostalCode) return false;

        b.Cvr ??= r.Cvr;
        b.CompanyForm ??= r.CompanyForm;
        b.StartDate ??= r.StartDate;
        b.IndustryCode ??= r.IndustryCode;
        b.IndustryText = r.IndustryText ?? b.IndustryText;
        if (b.Category == "generic" && r.Category != null) b.Category = r.Category;
        b.Phone ??= r.Phone;
        b.Email ??= r.Email;
        b.Street ??= r.Street;
        b.PostalCode ??= r.PostalCode;
        b.City ??= r.City;
        if (r.AdProtected == true) b.AdProtected = true;
        b.Employees ??= r.Employees;
        b.EmployeesInterval ??= r.EmployeesInterval;
        if (r.Website != null && b.Website == null && !ContactNormalizer.IsSocial(r.Website)) b.Website = r.Website;
        Recompute(b);
        return true;
    }

    public void Log(Business b, ActivityType type, string text)
        => _db.Activities.Add(new Activity { BusinessId = b.Id, Business = b, Type = type, Text = text });
}
