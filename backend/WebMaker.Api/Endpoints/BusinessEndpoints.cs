using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WebMaker.Api.Data;
using WebMaker.Api.Services;
using WebMaker.Api.Services.Categories;
using WebMaker.Api.Services.Outreach;
using WebMaker.Api.Services.Pricing;
using WebMaker.Api.Services.Sites;
using WebMaker.Api.Services.Sources;

namespace WebMaker.Api.Endpoints;

public static class BusinessEndpoints
{
    public static void MapBusinessEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/businesses");

        g.MapGet("/", async (AppDbContext db,
            string? q, string? category, string? websiteStatus, string? pipeline, string? postal, string? city,
            int? minScore, bool? hasPhone, bool? prospectsOnly, bool? followUpDue, string? sort, int page = 1, int pageSize = 50) =>
        {
            var query = db.Businesses.AsQueryable();
            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim();
                var digits = new string(term.Where(char.IsDigit).ToArray());
                query = query.Where(b => b.Name.Contains(term) || (b.City != null && b.City.Contains(term)) || (b.Cvr != null && digits.Length >= 4 && b.Cvr.Contains(digits)) || (b.Phone != null && digits.Length >= 4 && b.Phone.Replace(" ", "").Contains(digits)));
            }
            if (!string.IsNullOrWhiteSpace(category)) query = query.Where(b => b.Category == category);
            if (!string.IsNullOrWhiteSpace(websiteStatus))
            {
                var statuses = websiteStatus.Split(',').Select(s => Enum.TryParse<WebsiteStatus>(s, true, out var v) ? v : (WebsiteStatus?)null).Where(v => v.HasValue).Select(v => v!.Value).ToList();
                if (statuses.Count > 0) query = query.Where(b => statuses.Contains(b.WebsiteStatus));
            }
            if (!string.IsNullOrWhiteSpace(pipeline))
            {
                var statuses = pipeline.Split(',').Select(s => Enum.TryParse<PipelineStatus>(s, true, out var v) ? v : (PipelineStatus?)null).Where(v => v.HasValue).Select(v => v!.Value).ToList();
                if (statuses.Count > 0) query = query.Where(b => statuses.Contains(b.PipelineStatus));
            }
            if (!string.IsNullOrWhiteSpace(postal))
            {
                var parts = postal.Split('-', StringSplitOptions.TrimEntries);
                if (parts.Length == 2) query = query.Where(b => b.PostalCode != null && string.Compare(b.PostalCode, parts[0]) >= 0 && string.Compare(b.PostalCode, parts[1]) <= 0);
                else query = query.Where(b => b.PostalCode == postal.Trim());
            }
            if (!string.IsNullOrWhiteSpace(city)) query = query.Where(b => b.City != null && b.City.Contains(city.Trim()));
            if (minScore.HasValue) query = query.Where(b => b.LeadScore >= minScore.Value);
            if (hasPhone == true) query = query.Where(b => b.Phone != null && b.Phone != "");
            if (prospectsOnly == true)
                query = query.Where(b => !b.AdProtected && b.IsActive
                    && (b.WebsiteStatus == WebsiteStatus.None || b.WebsiteStatus == WebsiteStatus.SocialOnly || b.WebsiteStatus == WebsiteStatus.BrokenWebsite || b.WebsiteStatus == WebsiteStatus.Unknown)
                    && b.PipelineStatus != PipelineStatus.DoNotContact && b.PipelineStatus != PipelineStatus.Won && b.PipelineStatus != PipelineStatus.Lost);
            if (followUpDue == true)
            {
                var end = DateTime.UtcNow.Date.AddDays(1);
                query = query.Where(b => b.NextFollowUp != null && b.NextFollowUp < end);
            }

            query = sort switch
            {
                "name" => query.OrderBy(b => b.Name),
                "newest" => query.OrderByDescending(b => b.CreatedAt),
                "followup" => query.OrderBy(b => b.NextFollowUp == null).ThenBy(b => b.NextFollowUp),
                "price" => query.OrderByDescending(b => b.SuggestedSetupPrice),
                "contacted" => query.OrderByDescending(b => b.LastContactedAt),
                _ => query.OrderByDescending(b => b.LeadScore).ThenBy(b => b.Name)
            };

            pageSize = Math.Clamp(pageSize, 1, 200);
            page = Math.Max(1, page);
            var total = await query.CountAsync();
            var rows = await query.Skip((page - 1) * pageSize).Take(pageSize)
                .Select(b => new { B = b, HasSite = b.Sites.Any() }).ToListAsync();
            return Results.Ok(new PagedResult<BusinessListItem>(rows.Select(r => BusinessListItem.From(r.B, r.HasSite)).ToList(), total, page, pageSize));
        });

        g.MapGet("/{id:int}", async (int id, AppDbContext db, PriceEstimator pricing, SiteService sites, IOptions<WebMakerOptions> opt) =>
        {
            var b = await db.Businesses.FirstOrDefaultAsync(x => x.Id == id);
            if (b == null) return Results.NotFound();
            var activities = await db.Activities.Where(a => a.BusinessId == id).OrderByDescending(a => a.CreatedAt).Take(100).ToListAsync();
            var siteList = await db.Sites.Where(s => s.BusinessId == id).OrderByDescending(s => s.CreatedAt).ToListAsync();
            var deals = await db.Deals.Where(d => d.BusinessId == id).OrderByDescending(d => d.CreatedAt).ToListAsync();
            var reports = await db.FinancialReports.Where(f => f.BusinessId == id).OrderByDescending(f => f.Year).ToListAsync();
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
                outreach = OutreachTemplates.For(b, siteUrl, b.SuggestedSetupPrice ?? est.SetupRecommended, b.SuggestedMonthlyPrice ?? est.Monthly, opt.Value.Seller),
            });
        });

        g.MapPost("/", async (BusinessUpdate u, AppDbContext db, BusinessService svc) =>
        {
            if (string.IsNullOrWhiteSpace(u.Name)) return Results.BadRequest(new { error = "Navn mangler" });
            var b = new Business { Source = "manual", Name = u.Name.Trim() };
            Apply(b, u);
            if (u.Category == null) b.Category = CategoryCatalog.FromText(b.Name).Key;
            svc.Recompute(b);
            db.Businesses.Add(b);
            await db.SaveChangesAsync();
            return Results.Ok(new { b.Id });
        });

        g.MapPut("/{id:int}", async (int id, BusinessUpdate u, AppDbContext db, BusinessService svc) =>
        {
            var b = await db.Businesses.FirstOrDefaultAsync(x => x.Id == id);
            if (b == null) return Results.NotFound();
            Apply(b, u);
            svc.Recompute(b);
            await db.SaveChangesAsync();
            return Results.Ok(MapBusiness(b));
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
            return Results.Ok(new { b.WebsiteStatus, b.WebsiteCheckNote, b.Website });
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

        g.MapPost("/{id:int}/enrich", async (int id, AppDbContext db, BusinessService svc, CancellationToken ct) =>
        {
            var b = await db.Businesses.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (b == null) return Results.NotFound();
            bool ok;
            try { ok = await svc.EnrichAsync(b, ct); }
            catch (HttpRequestException ex) { return Results.Problem($"CVR-opslag fejlede: {ex.Message}", statusCode: 502); }
            if (ok) svc.Log(b, ActivityType.Enrichment, $"Beriget fra CVR ({b.Cvr})");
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
        if (u.Website != null) { b.Website = ContactNormalizer.Url(NullIfEmpty(u.Website)); b.WebsiteStatus = WebsiteStatus.Unknown; }
        if (u.FacebookUrl != null) b.FacebookUrl = ContactNormalizer.Url(NullIfEmpty(u.FacebookUrl));
        if (u.InstagramUrl != null) b.InstagramUrl = ContactNormalizer.Url(NullIfEmpty(u.InstagramUrl));
        if (u.OpeningHours != null) b.OpeningHours = NullIfEmpty(u.OpeningHours);
        if (u.ContactPerson != null) b.ContactPerson = NullIfEmpty(u.ContactPerson);
        if (u.ConsentToEmail.HasValue) b.ConsentToEmail = u.ConsentToEmail.Value;
        if (u.AdProtected.HasValue) b.AdProtected = u.AdProtected.Value;
        if (u.Employees.HasValue) b.Employees = u.Employees;
        if (u.WebsiteStatus.HasValue) { b.WebsiteStatus = u.WebsiteStatus.Value; b.WebsiteCheckNote = "Sat manuelt"; b.WebsiteCheckedAt = DateTime.UtcNow; }
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public static object MapBusiness(Business b) => new
    {
        b.Id, b.Name, b.Cvr, b.PNumber, b.CompanyForm, b.StartDate, b.IsActive, b.IndustryCode, b.IndustryText, b.Category,
        b.Street, b.PostalCode, b.City, b.Municipality, b.Latitude, b.Longitude, b.Phone, b.Email, b.Website, b.FacebookUrl,
        b.InstagramUrl, b.OpeningHours, b.AdProtected, b.WebsiteStatus, b.WebsiteCheckNote, b.WebsiteCheckedAt, b.Employees,
        b.EmployeesInterval, b.GrossProfit, b.Revenue, b.NetProfit, b.Equity, b.FinancialYear, b.FinancialsCheckedAt, b.LeadScore,
        b.SuggestedSetupPrice, b.SuggestedMonthlyPrice, b.PipelineStatus, b.NextFollowUp, b.LastContactedAt, b.ContactPerson,
        b.ConsentToEmail, b.Source, b.CreatedAt, b.UpdatedAt
    };
}
