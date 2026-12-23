using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WebMaker.Api.Data;
using WebMaker.Api.Services;
using WebMaker.Api.Services.Categories;
using WebMaker.Api.Services.Geocoding;
using WebMaker.Api.Services.Outreach;
using WebMaker.Api.Services.Pricing;
using WebMaker.Api.Services.Regions;
using WebMaker.Api.Services.Sites;
using WebMaker.Api.Services.Sources;
using WebMaker.Api.Services.WebsiteCheck;

namespace WebMaker.Api.Endpoints;

public static class BusinessEndpoints
{
    public static void MapBusinessEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/businesses");

        g.MapGet("/", async (AppDbContext db, [AsParameters] BusinessFilter f) =>
        {
            var query = f.Sorted(f.Apply(db.Businesses.AsQueryable()));
            var pageSize = Math.Clamp(f.PageSize ?? 50, 1, 200);
            var page = Math.Max(1, f.Page ?? 1);
            var total = await query.CountAsync();
            var rows = await query.Skip((page - 1) * pageSize).Take(pageSize)
                .Select(b => new { B = b, HasSite = b.Sites.Any() }).ToListAsync();
            return Results.Ok(new PagedResult<BusinessListItem>(rows.Select(r => BusinessListItem.From(r.B, r.HasSite)).ToList(), total, page, pageSize));
        });

        // Kort: alle virksomheder med placering, der matcher de samme filtre som listen
        g.MapGet("/map", async (AppDbContext db, [AsParameters] BusinessFilter f) =>
        {
            const int maxPoints = 5000;
            var query = f.Apply(db.Businesses.AsQueryable());
            var located = query.Where(b => b.Latitude != null && b.Longitude != null);
            var total = await query.CountAsync();
            var locatedCount = await located.CountAsync();
            var pending = await query.Where(b => b.Latitude == null && b.GeocodedAt == null && (b.PostalCode != null || (b.Street != null && b.City != null))).CountAsync();
            var points = await located
                .OrderByDescending(b => b.LeadScore).ThenBy(b => b.Id)
                .Take(maxPoints)
                .Select(b => new MapPoint(b.Id, b.Name, b.Latitude!.Value, b.Longitude!.Value, b.Category, b.WebsiteStatus, b.PipelineStatus,
                    b.LeadScore, b.Phone, b.Street, b.PostalCode, b.City, b.AdProtected, b.Sites.Any(), b.GeocodeNote))
                .ToListAsync();
            return Results.Ok(new MapResult(points, total, locatedCount, pending, total - locatedCount - pending, locatedCount > points.Count));
        });

        // Antal pr. region, by og branche – givet de øvrige filtre. Bruges til til-/fravalgs-filtrene.
        g.MapGet("/facets", async (AppDbContext db, [AsParameters] BusinessFilter f) =>
        {
            var regionCounts = await f.Apply(db.Businesses.AsQueryable(), skip: "region")
                .GroupBy(b => b.Region).Select(x => new { Key = x.Key, Count = x.Count() }).ToListAsync();
            var cityCounts = await f.Apply(db.Businesses.AsQueryable(), skip: "city")
                .Where(b => b.City != null)
                .GroupBy(b => new { b.City, b.Region }).Select(x => new { x.Key.City, x.Key.Region, Count = x.Count() }).ToListAsync();
            var categoryCounts = await f.Apply(db.Businesses.AsQueryable(), skip: "category")
                .GroupBy(b => b.Category).Select(x => new { Key = x.Key, Count = x.Count() }).ToListAsync();

            var regions = RegionCatalog.All.Select(r => new FacetItem(r.Key, r.Name, regionCounts.Where(c => c.Key == r.Key).Sum(c => c.Count), null)).ToList();
            var unknown = regionCounts.Where(c => c.Key == null).Sum(c => c.Count);
            if (unknown > 0) regions.Add(new FacetItem("Ukendt", "Ukendt region", unknown, null));

            // Byer: dem der findes i databasen (med antal) + alle danske postdistrikter i de valgte regioner (antal 0),
            // så man kan vælge en by, før der er hentet data fra den
            var dbCities = cityCounts.GroupBy(c => c.City!, StringComparer.OrdinalIgnoreCase)
                .Select(x => new FacetItem(x.Key, x.Key, x.Sum(c => c.Count), x.OrderByDescending(c => c.Count).First().Region ?? PostalTowns.Get(x.Key)?.Region))
                .ToList();
            var known = new HashSet<string>(dbCities.Select(c => c.Value), StringComparer.OrdinalIgnoreCase);
            var staticCities = PostalTowns.InRegions(BusinessFilter.Split(f.Regions), BusinessFilter.Split(f.ExcludeRegions))
                .Where(t => !known.Contains(t.Name))
                .Select(t => new FacetItem(t.Name, t.Name, 0, t.Region));
            var cities = dbCities.Concat(staticCities)
                .OrderByDescending(c => c.Count).ThenBy(c => c.Label, StringComparer.Create(new System.Globalization.CultureInfo("da-DK"), false)).ToList();

            var categories = CategoryCatalog.All.Concat(new[] { CategoryCatalog.Generic })
                .Select(c => new FacetItem(c.Key, $"{c.Icon} {c.Label}", categoryCounts.Where(x => x.Key == c.Key).Sum(x => x.Count), null))
                .OrderByDescending(c => c.Count).ToList();

            return Results.Ok(new { regions, cities, categories });
        });

        g.MapGet("/{id:int}", async (int id, AppDbContext db, PriceEstimator pricing, SiteService sites, IOptions<WebMakerOptions> opt) =>
        {
            var b = await db.Businesses.FirstOrDefaultAsync(x => x.Id == id);
            if (b == null) return Results.NotFound();
            var activities = await db.Activities.Where(a => a.BusinessId == id).OrderByDescending(a => a.CreatedAt).Take(100).ToListAsync();
            var siteList = await db.Sites.Where(s => s.BusinessId == id).OrderByDescending(s => s.CreatedAt).ToListAsync();
            var deals = await db.Deals.Where(d => d.BusinessId == id).OrderByDescending(d => d.CreatedAt).ToListAsync();
            var reports = await db.FinancialReports.Where(f => f.BusinessId == id).OrderByDescending(f => f.Year).ToListAsync();
            var checks = await db.WebsiteCheckRuns.Where(r => r.BusinessId == id).OrderByDescending(r => r.CheckedAt).Take(5).ToListAsync();
            var est = pricing.Estimate(b);
            var siteUrl = siteList.Count > 0 ? sites.PublicUrl(siteList[0]) : null;
            var cat = CategoryCatalog.Get(b.Category);

            return Results.Ok(new
            {
                business = MapBusiness(b),
                category = new { cat.Key, cat.Label, cat.Icon },
                estimate = est,
                sites = siteList.Select(s => new { s.Id, s.Slug, s.Status, s.Views, s.LastViewedAt, s.CreatedAt, s.CustomDomain, url = sites.PublicUrl(s) }),
                deals = deals.Select(d => new { d.Id, d.SetupPrice, d.MonthlyPrice, d.Status, d.CreatedAt, d.AcceptedAt, d.CancelledAt, d.Notes, d.SiteId }),
                financials = reports.Select(f => new { f.Year, f.PeriodStart, f.PeriodEnd, f.Revenue, f.GrossProfit, f.NetProfit, f.Equity, f.Employees, f.SourceUrl }),
                activities = activities.Select(a => new { a.Id, a.Type, a.Text, a.CreatedAt }),
                websiteChecks = checks.Select(MapCheck),
                outreach = OutreachTemplates.For(b, siteUrl, b.SuggestedSetupPrice ?? est.SetupRecommended, b.SuggestedMonthlyPrice ?? est.Monthly, opt.Value.Seller),
            });
        });

        g.MapPost("/", async (BusinessUpdate u, AppDbContext db, BusinessService svc, Geocoder geocoder, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(u.Name)) return Results.BadRequest(new { error = "Navn mangler" });
            var b = new Business { Source = "manual", Name = u.Name.Trim() };
            Apply(b, u);
            if (u.Category == null) b.Category = CategoryCatalog.FromText(b.Name).Key;
            svc.Recompute(b);
            if (Geocoder.HasAddress(b)) await geocoder.GeocodeAsync(b, ct);
            db.Businesses.Add(b);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { b.Id });
        });

        g.MapPut("/{id:int}", async (int id, BusinessUpdate u, AppDbContext db, BusinessService svc, Geocoder geocoder, CancellationToken ct) =>
        {
            var b = await db.Businesses.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (b == null) return Results.NotFound();
            var oldAddress = (b.Street, b.PostalCode, b.City);
            Apply(b, u);
            svc.Recompute(b);
            if ((b.Street, b.PostalCode, b.City) != oldAddress)
            {
                // Ny adresse: den gamle placering passer ikke længere
                b.Latitude = b.Longitude = null;
                b.GeocodedAt = null;
                b.GeocodeNote = null;
                if (Geocoder.HasAddress(b)) await geocoder.GeocodeAsync(b, ct);
            }
            await db.SaveChangesAsync(ct);
            return Results.Ok(MapBusiness(b));
        });

        g.MapPost("/{id:int}/geocode", async (int id, AppDbContext db, Geocoder geocoder, CancellationToken ct) =>
        {
            var b = await db.Businesses.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (b == null) return Results.NotFound();
            if (!Geocoder.HasAddress(b)) return Results.BadRequest(new { error = "Virksomheden har ingen adresse at slå op." });
            var found = await geocoder.GeocodeAsync(b, ct);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { found, b.Latitude, b.Longitude, b.GeocodeNote });
        });

        g.MapDelete("/{id:int}", async (int id, AppDbContext db) =>
        {
            var b = await db.Businesses.FirstOrDefaultAsync(x => x.Id == id);
            if (b == null) return Results.NotFound();
            db.Businesses.Remove(b);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        g.MapPost("/{id:int}/check-website", async (int id, AppDbContext db, BusinessService svc, CancellationToken ct) =>
        {
            var b = await db.Businesses.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (b == null) return Results.NotFound();
            await svc.CheckWebsiteAsync(b, ct);
            svc.Log(b, ActivityType.Enrichment, $"Hjemmesidetjek: {PriceEstimator.WebsiteLabel(b.WebsiteStatus)} – {b.WebsiteCheckNote}");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { b.WebsiteStatus, b.WebsiteCheckNote, b.Website, b.WebsiteMatchScore, b.ExcludedReason });
        });

        g.MapPost("/{id:int}/fetch-financials", async (int id, AppDbContext db, BusinessService svc, CancellationToken ct) =>
        {
            var b = await db.Businesses.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (b == null) return Results.NotFound();
            if (b.Cvr == null) return Results.BadRequest(new { error = "Virksomheden har intet CVR-nummer. Berig fra CVR først." });
            bool ok;
            try { ok = await svc.FetchFinancialsAsync(b, ct); }
            catch (HttpRequestException ex) { return Results.Problem($"Kunne ikke hente regnskab: {ex.Message}", statusCode: 502); }
            svc.Log(b, ActivityType.Enrichment, ok ? $"Regnskab {b.FinancialYear} hentet" : "Intet offentligt regnskab fundet (fx enkeltmandsvirksomhed)");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { found = ok, b.FinancialYear, b.GrossProfit, b.Revenue, b.NetProfit, b.Equity });
        });

        g.MapPost("/{id:int}/enrich", async (int id, AppDbContext db, BusinessService svc, Geocoder geocoder, CancellationToken ct) =>
        {
            var b = await db.Businesses.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (b == null) return Results.NotFound();
            bool ok;
            try { ok = await svc.EnrichAsync(b, ct); }
            catch (HttpRequestException ex) { return Results.Problem($"CVR-opslag fejlede: {ex.Message}", statusCode: 502); }
            if (ok) svc.Log(b, ActivityType.Enrichment, $"Beriget fra CVR ({b.Cvr})");
            if (ok && b.Latitude == null && Geocoder.HasAddress(b)) await geocoder.GeocodeAsync(b, ct);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { found = ok, business = MapBusiness(b) });
        });

        g.MapPost("/{id:int}/activities", async (int id, ActivityCreate a, AppDbContext db, BusinessService svc) =>
        {
            var b = await db.Businesses.FirstOrDefaultAsync(x => x.Id == id);
            if (b == null) return Results.NotFound();
            var text = a.Text?.Trim() ?? "";
            if (a.PipelineStatus.HasValue && a.PipelineStatus != b.PipelineStatus)
            {
                text = $"{(text.Length > 0 ? text + " · " : "")}Status: {b.PipelineStatus} → {a.PipelineStatus}";
                b.PipelineStatus = a.PipelineStatus.Value;
            }
            if (a.NextFollowUp.HasValue) b.NextFollowUp = a.NextFollowUp;
            if (a.ClearFollowUp) b.NextFollowUp = null;
            if (a.Type is ActivityType.Call or ActivityType.Sms or ActivityType.Email) b.LastContactedAt = DateTime.UtcNow;
            if (text.Length > 0 || a.Type != ActivityType.Note) svc.Log(b, a.Type, text.Length > 0 ? text : a.Type.ToString());
            svc.Recompute(b);
            await db.SaveChangesAsync();
            return Results.Ok(MapBusiness(b));
        });

        g.MapPost("/{id:int}/sites", async (int id, GenerateSiteRequest r, AppDbContext db, SiteService sites, CancellationToken ct) =>
        {
            var b = await db.Businesses.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (b == null) return Results.NotFound();
            var (site, created) = await sites.CreateForBusinessAsync(b, r.UseAi, r.Instruction, r.ForceNew, ct);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { site.Id, site.Slug, created, url = sites.PublicUrl(site) });
        });

        g.MapPost("/{id:int}/deals", async (int id, DealCreate d, AppDbContext db, BusinessService svc) =>
        {
            var b = await db.Businesses.FirstOrDefaultAsync(x => x.Id == id);
            if (b == null) return Results.NotFound();
            var deal = new Deal { BusinessId = id, SetupPrice = d.SetupPrice, MonthlyPrice = d.MonthlyPrice, SiteId = d.SiteId, Status = d.Status, Notes = d.Notes };
            if (deal.Status is DealStatus.Accepted or DealStatus.Active) { deal.AcceptedAt = DateTime.UtcNow; b.PipelineStatus = PipelineStatus.Won; }
            else if (b.PipelineStatus is PipelineStatus.New or PipelineStatus.Interested or PipelineStatus.CallBack or PipelineStatus.NoAnswer) b.PipelineStatus = PipelineStatus.Offered;
            db.Deals.Add(deal);
            svc.Log(b, ActivityType.DealChange, $"Tilbud: {PriceEstimator.Kr(d.SetupPrice)} + {PriceEstimator.Kr(d.MonthlyPrice)}/md. ({deal.Status})");
            await db.SaveChangesAsync();
            return Results.Ok(new { deal.Id });
        });
    }

    private static void Apply(Business b, BusinessUpdate u)
    {
        if (u.Name != null) b.Name = u.Name.Trim();
        if (u.Category != null) b.Category = CategoryCatalog.Get(u.Category).Key;
        if (u.Cvr != null) b.Cvr = NullIfEmpty(new string(u.Cvr.Where(char.IsDigit).ToArray()));
        if (u.Street != null) b.Street = NullIfEmpty(u.Street);
        if (u.PostalCode != null) b.PostalCode = NullIfEmpty(u.PostalCode);
        if (u.City != null) b.City = NullIfEmpty(u.City);
        if (u.Phone != null) b.Phone = ContactNormalizer.Phone(NullIfEmpty(u.Phone));
        if (u.Email != null) b.Email = NullIfEmpty(u.Email);
        if (u.Website != null) { b.Website = ContactNormalizer.Url(NullIfEmpty(u.Website)); b.WebsiteStatus = WebsiteStatus.NotChecked; }
        if (u.FacebookUrl != null) b.FacebookUrl = ContactNormalizer.Url(NullIfEmpty(u.FacebookUrl));
        if (u.InstagramUrl != null) b.InstagramUrl = ContactNormalizer.Url(NullIfEmpty(u.InstagramUrl));
        if (u.OpeningHours != null) b.OpeningHours = NullIfEmpty(u.OpeningHours);
        if (u.ContactPerson != null) b.ContactPerson = NullIfEmpty(u.ContactPerson);
        if (u.ConsentToEmail.HasValue) b.ConsentToEmail = u.ConsentToEmail.Value;
        if (u.AdProtected.HasValue) b.AdProtected = u.AdProtected.Value;
        if (u.Employees.HasValue) b.Employees = u.Employees;
        if (u.WebsiteStatus.HasValue) { b.WebsiteStatus = u.WebsiteStatus.Value; b.WebsiteCheckNote = "Sat manuelt"; b.WebsiteCheckedAt = DateTime.UtcNow; b.WebsiteMatchScore = null; }
        if (u.ManualInclude.HasValue) b.ManualInclude = u.ManualInclude.Value;
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public static object MapBusiness(Business b) => new
    {
        b.Id, b.Name, b.Cvr, b.PNumber, b.CompanyForm, b.StartDate, b.IsActive, b.IndustryCode, b.IndustryText, b.Category,
        b.Street, b.PostalCode, b.City, b.Municipality, b.Region, b.Latitude, b.Longitude, b.Phone, b.Email, b.Website, b.FacebookUrl,
        b.InstagramUrl, b.OpeningHours, b.AdProtected, b.WebsiteStatus, b.WebsiteCheckNote, b.WebsiteCheckedAt, b.Employees,
        b.EmployeesInterval, b.GrossProfit, b.Revenue, b.NetProfit, b.Equity, b.FinancialYear, b.FinancialsCheckedAt, b.LeadScore,
        b.SuggestedSetupPrice, b.SuggestedMonthlyPrice, b.PipelineStatus, b.NextFollowUp, b.LastContactedAt, b.ContactPerson,
        b.ConsentToEmail, b.Source, b.CreatedAt, b.UpdatedAt, b.GeocodeNote, b.WebsiteMatchScore, b.ExcludedReason, b.ManualInclude
    };

    public static object MapCheck(WebsiteCheckRun r)
    {
        WebsiteEvidence? evidence = null;
        try { evidence = System.Text.Json.JsonSerializer.Deserialize<WebsiteEvidence>(r.EvidenceJson, BusinessService.EvidenceJson); }
        catch (System.Text.Json.JsonException) { }
        return new { r.Id, r.CheckedAt, r.Status, r.Url, r.MatchScore, r.Reason, r.WebSearch, r.DurationMs, evidence };
    }
}
