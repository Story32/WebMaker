using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WebMaker.Api.Data;
using WebMaker.Api.Services;
using WebMaker.Api.Services.Categories;
using WebMaker.Api.Services.Commands;
using WebMaker.Api.Services.Geocoding;
using WebMaker.Api.Services.Import;
using WebMaker.Api.Services.Pricing;
using WebMaker.Api.Services.Sites;
using WebMaker.Api.Services.Sources;
using WebMaker.Api.Services.WebsiteCheck;

namespace WebMaker.Api.Endpoints;

public static class MiscEndpoints
{
    public static void MapAuthEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/auth").AllowAnonymous();

        g.MapPost("/login", async (LoginRequest req, HttpContext http, IOptions<WebMakerOptions> opt) =>
        {
            var expected = Encoding.UTF8.GetBytes(opt.Value.AdminPassword ?? "");
            var given = Encoding.UTF8.GetBytes(req.Password ?? "");
            if (expected.Length == 0 || !CryptographicOperations.FixedTimeEquals(SHA256.HashData(expected), SHA256.HashData(given)))
            {
                await Task.Delay(600);
                return Results.Unauthorized();
            }
            var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.Name, "admin") }, CookieAuthenticationDefaults.AuthenticationScheme);
            await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity),
                new AuthenticationProperties { IsPersistent = true, ExpiresUtc = DateTimeOffset.UtcNow.AddDays(30) });
            return Results.Ok(new { ok = true });
        });

        g.MapPost("/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.Ok(new { ok = true });
        });

        g.MapGet("/me", (HttpContext http) => http.User.Identity?.IsAuthenticated == true ? Results.Ok(new { user = "admin" }) : Results.Unauthorized());
    }

    public static void MapMiscEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/dashboard", async (AppDbContext db, WebsiteChecker checker, IUsageBudget budget, IOptions<WebMakerOptions> opt) =>
        {
            var today = DateTime.UtcNow.Date;
            var total = await db.Businesses.CountAsync(b => b.ExcludedReason == null);
            var excluded = await db.Businesses.CountAsync(b => b.ExcludedReason != null);
            var byWebsite = await db.Businesses.Where(b => b.ExcludedReason == null).GroupBy(b => b.WebsiteStatus).Select(g => new { status = g.Key, count = g.Count() }).ToListAsync();
            var byPipeline = await db.Businesses.GroupBy(b => b.PipelineStatus).Select(g => new { status = g.Key, count = g.Count() }).ToListAsync();
            var prospects = await db.Businesses.CountAsync(b => !b.AdProtected && b.IsActive && b.Phone != null && b.ExcludedReason == null
                && (b.WebsiteStatus == WebsiteStatus.NoWebsiteFound || b.WebsiteStatus == WebsiteStatus.SocialOnly || b.WebsiteStatus == WebsiteStatus.BrokenWebsite)
                && b.PipelineStatus == PipelineStatus.New);
            var followUps = await db.Businesses.Where(b => b.NextFollowUp != null && b.NextFollowUp < today.AddDays(1))
                .OrderBy(b => b.NextFollowUp).Take(20)
                .Select(b => new { b.Id, b.Name, b.Phone, b.City, b.NextFollowUp, b.PipelineStatus }).ToListAsync();
            var activeDeals = await db.Deals.Where(d => d.Status == DealStatus.Active || d.Status == DealStatus.Accepted).ToListAsync();
            var monthStart = new DateTime(today.Year, today.Month, 1, 0, 0, 0, DateTimeKind.Utc);
            var sites = await db.Sites.CountAsync();
            var liveSites = await db.Sites.CountAsync(s => s.Status == SiteStatus.Live);
            var viewedToday = await db.Sites.Where(s => s.LastViewedAt != null && s.LastViewedAt >= today)
                .Select(s => new { s.Id, s.Slug, s.BusinessId, businessName = s.Business!.Name, s.LastViewedAt, s.Views }).ToListAsync();
            var callsThisWeek = await db.Activities.CountAsync(a => a.Type == ActivityType.Call && a.CreatedAt >= today.AddDays(-7));
            var recent = await db.Activities.OrderByDescending(a => a.CreatedAt).Take(25)
                .Select(a => new { a.Id, a.Type, a.Text, a.CreatedAt, a.BusinessId, businessName = a.Business!.Name }).ToListAsync();
            var unread = await db.ContactSubmissions.CountAsync(c => !c.Handled);

            return Results.Ok(new
            {
                total, excluded, prospects, byWebsite,
                verification = new
                {
                    webSearchConfigured = checker.WebSearchConfigured,
                    webSearchUsedThisMonth = await budget.UsedAsync(BraveSearchClient.Provider, DbUsageBudget.Month()),
                    webSearchMonthlyBudget = opt.Value.Verification.Brave.MonthlyBudget,
                    cvrLookupsToday = await budget.UsedAsync("cvrapi", DbUsageBudget.Day()),
                    cvrDailyBudget = opt.Value.Verification.CvrDailyBudget,
                }, byPipeline, followUps, sites, liveSites, viewedToday, callsThisWeek, recent, unread,
                mrr = activeDeals.Sum(d => d.MonthlyPrice),
                customers = activeDeals.Count,
                setupRevenueThisMonth = activeDeals.Where(d => d.AcceptedAt >= monthStart).Sum(d => d.SetupPrice),
                setupRevenueTotal = activeDeals.Sum(d => d.SetupPrice),
            });
        });

        api.MapGet("/categories", () => CategoryCatalog.All.Concat(new[] { CategoryCatalog.Generic })
            .Select(c => new { c.Key, c.Label, c.Icon, c.CvrPrefixes, c.PrimaryColor, c.AccentColor }));

        api.MapGet("/settings/status", (IOptions<WebMakerOptions> opt, CvrClient cvr, AiCopywriter ai) => Results.Ok(new
        {
            publicBaseUrl = opt.Value.PublicBaseUrl,
            seller = opt.Value.Seller,
            cvrSystemToSystem = cvr.IsConfigured,
            ai = ai.Enabled,
            aiModel = opt.Value.Ai.Model,
            pricing = opt.Value.Pricing
        }));

        api.MapGet("/pricing/{id:int}", async (int id, AppDbContext db, PriceEstimator pricing) =>
        {
            var b = await db.Businesses.FirstOrDefaultAsync(x => x.Id == id);
            return b == null ? Results.NotFound() : Results.Ok(pricing.Estimate(b));
        });

        // Kommando: "lav website til frisør carl"
        api.MapPost("/command", async (CommandRequest req, CommandService svc, CancellationToken ct)
            => Results.Ok(await svc.ExecuteAsync(req, ct)));

        // Deals
        api.MapGet("/deals", async (AppDbContext db) =>
        {
            var list = await db.Deals.Include(d => d.Business).OrderByDescending(d => d.CreatedAt).Take(500).ToListAsync();
            return Results.Ok(list.Select(d => new { d.Id, d.BusinessId, businessName = d.Business!.Name, d.SetupPrice, d.MonthlyPrice, d.Status, d.CreatedAt, d.AcceptedAt, d.CancelledAt, d.Notes, d.SiteId }));
        });

        api.MapPut("/deals/{id:int}", async (int id, DealUpdate u, AppDbContext db, BusinessService svc) =>
        {
            var d = await db.Deals.Include(x => x.Business).FirstOrDefaultAsync(x => x.Id == id);
            if (d == null) return Results.NotFound();
            if (u.SetupPrice.HasValue) d.SetupPrice = u.SetupPrice.Value;
            if (u.MonthlyPrice.HasValue) d.MonthlyPrice = u.MonthlyPrice.Value;
            if (u.Notes != null) d.Notes = u.Notes;
            if (u.Status.HasValue && u.Status != d.Status)
            {
                d.Status = u.Status.Value;
                var b = d.Business!;
                switch (d.Status)
                {
                    case DealStatus.Accepted:
                    case DealStatus.Active:
                        d.AcceptedAt ??= DateTime.UtcNow;
                        b.PipelineStatus = PipelineStatus.Won;
                        if (d.Status == DealStatus.Active && d.SiteId.HasValue)
                        {
                            var site = await db.Sites.FirstOrDefaultAsync(s => s.Id == d.SiteId);
                            if (site != null && site.Status == SiteStatus.Draft) { site.Status = SiteStatus.Live; site.PublishedAt ??= DateTime.UtcNow; }
                        }
                        break;
                    case DealStatus.Cancelled:
                        d.CancelledAt = DateTime.UtcNow;
                        break;
                }
                svc.Log(b, ActivityType.DealChange, $"Aftale {PriceEstimator.Kr(d.SetupPrice)} + {PriceEstimator.Kr(d.MonthlyPrice)}/md. → {d.Status}");
            }
            await db.SaveChangesAsync();
            return Results.Ok(new { d.Id, d.Status });
        });

        // Imports
        api.MapGet("/imports", async (AppDbContext db, ImportProgress progress) =>
        {
            var jobs = await db.ImportJobs.OrderByDescending(j => j.CreatedAt).Take(50).ToListAsync();
            // Fremdrift for kørende job (fase, x af y, starttidspunkt)
            return Results.Ok(jobs.Select(j => new
            {
                j.Id, j.Source, j.Query, j.Status, j.Found, j.Created, j.Updated, j.WithoutWebsite, j.Excluded, j.Error, j.CreatedAt, j.FinishedAt,
                progress = j.Status == "Running" ? progress.Get(j.Id) : null,
            }));
        });

        // "Søg" på Find kunder: hent virksomheder fra kilderne for de valgte regioner/byer/brancher.
        // Samme søgning hentes højst én gang pr. døgn (medmindre den fejlede).
        api.MapPost("/imports/search", async (SearchFetchRequest req, AppDbContext db, ImportQueue queue, CvrClient cvr) =>
        {
            var plan = SearchFetchPlanner.Plan(req.Regions ?? new(), req.Cities ?? new(), req.Categories ?? new(), cvr.IsConfigured);
            if (plan.Error != null) return Results.BadRequest(new { error = plan.Error });

            var since = DateTime.UtcNow.AddHours(-24);
            var recent = await db.ImportJobs.Where(j => j.CreatedAt > since && j.Status != "Failed" && (j.Source == "osm" || j.Source == "cvr"))
                .OrderByDescending(j => j.Id)
                .Select(j => new { j.Id, j.Query, j.Status }).ToListAsync();
            var jobIds = new List<int>();
            var reused = new List<int>();
            foreach (var r in plan.Requests)
            {
                var query = JsonSerializer.Serialize(r, ImportWorker.Json);
                r.Background = true;
                var retried = JsonSerializer.Serialize(r, ImportWorker.Json); // samme søgning, hentet i baggrunden efter et timeout
                r.Background = false;
                var same = recent.FirstOrDefault(j => j.Query == query || (j.Query == retried && j.Status == "Done"));
                if (same != null) { reused.Add(same.Id); continue; }
                var job = new ImportJob { Source = r.Source, Query = query, Status = "Queued" };
                db.ImportJobs.Add(job);
                await db.SaveChangesAsync();
                await queue.EnqueueAsync(job.Id);
                jobIds.Add(job.Id);
            }
            return Results.Ok(new { jobIds, reusedJobIds = reused, plan.Areas, cvr = cvr.IsConfigured });
        });

        api.MapPost("/imports", async (ImportRequest req, AppDbContext db, ImportQueue queue, CvrClient cvr) =>
        {
            if (req.Source == "cvr" && !cvr.IsConfigured)
                return Results.BadRequest(new { error = "CVR System-til-system er ikke sat op. Indtast brugernavn/adgangskode i appsettings (WebMaker:Cvr) – eller brug OpenStreetMap/CSV." });
            if (req.Source == "osm" && string.IsNullOrWhiteSpace(req.Osm?.Area))
                return Results.BadRequest(new { error = "Angiv et område, fx \"Odense Kommune\"." });
            var job = new ImportJob
            {
                Source = req.Source,
                Query = JsonSerializer.Serialize(req, ImportWorker.Json),
                Status = "Queued"
            };
            db.ImportJobs.Add(job);
            await db.SaveChangesAsync();
            await queue.EnqueueAsync(job.Id, ImportQueue.IsBackground(req.Source, req));
            return Results.Ok(new { job.Id });
        });

        api.MapPost("/imports/csv", async (HttpRequest req, AppDbContext db, BusinessService svc, ImportQueue queue) =>
        {
            if (!req.HasFormContentType) return Results.BadRequest(new { error = "Upload en CSV-fil" });
            var form = await req.ReadFormAsync();
            var file = form.Files.FirstOrDefault();
            if (file == null || file.Length == 0) return Results.BadRequest(new { error = "Tom fil" });
            if (file.Length > 20_000_000) return Results.BadRequest(new { error = "Filen er for stor (max 20 MB)" });
            string text;
            using (var reader = new StreamReader(file.OpenReadStream(), Encoding.UTF8, detectEncodingFromByteOrderMarks: true)) text = await reader.ReadToEndAsync();
            List<RawBusiness> rows;
            try { rows = CsvImporter.Parse(text); }
            catch (FormatException ex) { return Results.BadRequest(new { error = ex.Message }); }

            var job = new ImportJob { Source = "csv", Query = file.FileName, Status = "Running", Found = rows.Count };
            db.ImportJobs.Add(job);
            var touched = new List<Business>();
            foreach (var r in rows)
            {
                var (b, created) = await svc.UpsertAsync(r);
                if (created) job.Created++; else job.Updated++;
                touched.Add(b);
            }
            job.Status = "Done";
            job.FinishedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();

            // Tjek hjemmesider i baggrunden
            var ids = touched.Where(b => b.WebsiteStatus == WebsiteStatus.NotChecked && b.ExcludedReason == null).Select(b => b.Id).ToList();
            if (ids.Count > 0)
            {
                var check = new ImportJob { Source = "check", Status = "Queued", Query = JsonSerializer.Serialize(new ImportRequest { Source = "check", BusinessIds = ids, Limit = ids.Count }, ImportWorker.Json) };
                db.ImportJobs.Add(check);
                await db.SaveChangesAsync();
                await queue.EnqueueAsync(check.Id, background: true);
            }
            // Rækker uden lat/lon får en placering ud fra adressen
            await queue.EnqueueGeocodeAsync(db, touched.Where(b => b.Latitude == null && Geocoder.HasAddress(b)).Select(b => b.Id).ToList());
            return Results.Ok(new { job.Id, job.Found, job.Created, job.Updated });
        }).DisableAntiforgery();
    }
}
