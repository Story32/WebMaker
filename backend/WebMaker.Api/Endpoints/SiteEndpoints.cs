using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WebMaker.Api.Data;
using WebMaker.Api.Services.Sites;

namespace WebMaker.Api.Endpoints;

public static class SiteEndpoints
{
    public static void MapSiteAdminEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/sites");

        g.MapGet("/", async (AppDbContext db, SiteService sites, string? status) =>
        {
            var q = db.Sites.Include(s => s.Business).AsQueryable();
            if (Enum.TryParse<SiteStatus>(status, true, out var st)) q = q.Where(s => s.Status == st);
            var list = await q.OrderByDescending(s => s.UpdatedAt).Take(500).ToListAsync();
            var subs = await db.ContactSubmissions.Where(c => !c.Handled).GroupBy(c => c.SiteId).Select(g => new { SiteId = g.Key, Count = g.Count() }).ToListAsync();
            return Results.Ok(list.Select(s => new
            {
                s.Id, s.Slug, s.Status, s.Views, s.LastViewedAt, s.CreatedAt, s.UpdatedAt, s.PublishedAt, s.CustomDomain, s.Template,
                businessId = s.BusinessId, businessName = s.Business!.Name, businessCity = s.Business.City, pipelineStatus = s.Business.PipelineStatus,
                url = sites.PublicUrl(s),
                unreadMessages = subs.FirstOrDefault(x => x.SiteId == s.Id)?.Count ?? 0
            }));
        });

        g.MapGet("/{id:int}", async (int id, AppDbContext db, SiteService sites) =>
        {
            var s = await db.Sites.Include(x => x.Business).FirstOrDefaultAsync(x => x.Id == id);
            if (s == null) return Results.NotFound();
            var submissions = await db.ContactSubmissions.Where(c => c.SiteId == id).OrderByDescending(c => c.CreatedAt).Take(100).ToListAsync();
            return Results.Ok(new
            {
                s.Id, s.Slug, s.Status, s.Views, s.LastViewedAt, s.CreatedAt, s.UpdatedAt, s.PublishedAt, s.CustomDomain, s.Template,
                businessId = s.BusinessId, businessName = s.Business!.Name, url = sites.PublicUrl(s),
                previewUrl = $"/s/{s.Slug}?preview=1",
                content = SiteContent.FromJson(s.ContentJson),
                submissions = submissions.Select(c => new { c.Id, c.Name, c.Email, c.Phone, c.Message, c.Handled, c.CreatedAt })
            });
        });

        g.MapPut("/{id:int}", async (int id, SiteUpdate u, AppDbContext db) =>
        {
            var s = await db.Sites.Include(x => x.Business).FirstOrDefaultAsync(x => x.Id == id);
            if (s == null) return Results.NotFound();
            if (u.Content != null) { s.ContentJson = u.Content.ToJson(); s.Theme = u.Content.Layout; }
            if (u.CustomDomain != null)
            {
                var d = u.CustomDomain.Trim().ToLowerInvariant().Replace("https://", "").Replace("http://", "").TrimEnd('/');
                s.CustomDomain = d.Length == 0 ? null : d;
            }
            if (u.Status.HasValue && u.Status != s.Status)
            {
                s.Status = u.Status.Value;
                if (s.Status == SiteStatus.Live) s.PublishedAt ??= DateTime.UtcNow;
                db.Activities.Add(new Activity { BusinessId = s.BusinessId, Type = ActivityType.Note, Text = $"Side /s/{s.Slug} sat til {s.Status}" });
            }
            s.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(new { s.Id, s.Status });
        });

        g.MapPost("/{id:int}/regenerate", async (int id, RegenerateRequest r, AppDbContext db, SiteService sites, CancellationToken ct) =>
        {
            var s = await db.Sites.Include(x => x.Business).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (s == null) return Results.NotFound();
            await sites.RegenerateAsync(s, s.Business!, r.UseAi, r.Instruction, r.KeepEdits, ct);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { s.Id, content = SiteContent.FromJson(s.ContentJson) });
        });

        g.MapDelete("/{id:int}", async (int id, AppDbContext db) =>
        {
            var s = await db.Sites.FirstOrDefaultAsync(x => x.Id == id);
            if (s == null) return Results.NotFound();
            db.Sites.Remove(s);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        api.MapGet("/submissions", async (AppDbContext db, bool? unhandled) =>
        {
            var q = db.ContactSubmissions.Include(c => c.Site).ThenInclude(s => s!.Business).AsQueryable();
            if (unhandled == true) q = q.Where(c => !c.Handled);
            var list = await q.OrderByDescending(c => c.CreatedAt).Take(300).ToListAsync();
            return Results.Ok(list.Select(c => new { c.Id, c.Name, c.Email, c.Phone, c.Message, c.Handled, c.CreatedAt, c.SiteId, siteSlug = c.Site!.Slug, businessId = c.Site.BusinessId, businessName = c.Site.Business!.Name }));
        });

        api.MapPut("/submissions/{id:int}/handled", async (int id, AppDbContext db) =>
        {
            var c = await db.ContactSubmissions.FirstOrDefaultAsync(x => x.Id == id);
            if (c == null) return Results.NotFound();
            c.Handled = !c.Handled;
            await db.SaveChangesAsync();
            return Results.Ok(new { c.Id, c.Handled });
        });
    }

    /// <summary>Offentlige sider: /s/{slug} og kontaktformular. Ingen login.</summary>
    public static void MapPublicSiteEndpoints(this WebApplication app)
    {
        app.MapGet("/s/{slug}", async (string slug, HttpContext http, AppDbContext db, IOptions<WebMakerOptions> opt, bool? preview, bool? sent) =>
        {
            var s = await db.Sites.FirstOrDefaultAsync(x => x.Slug == slug);
            var isAdmin = http.User.Identity?.IsAuthenticated == true;
            if (s == null || (s.Status == SiteStatus.Paused && !isAdmin)) return Results.Content(SiteRenderer.NotFound(), "text/html; charset=utf-8", statusCode: 404);
            await TrackViewAsync(db, s, http, preview == true || isAdmin);
            return Html(s, opt.Value, sent == true, preview == true);
        }).AllowAnonymous();

        app.MapPost("/s/{slug}/contact", async (string slug, HttpRequest req, AppDbContext db) =>
        {
            var s = await db.Sites.FirstOrDefaultAsync(x => x.Slug == slug);
            if (s == null) return Results.NotFound();
            await SaveSubmissionAsync(db, s, req);
            return Results.Redirect($"/s/{slug}?sent=1#kontakt");
        }).AllowAnonymous().DisableAntiforgery();
    }

    /// <summary>Når en kunde har koblet sit eget domæne på (CustomDomain), serveres siden direkte på "/".</summary>
    public static IApplicationBuilder UseCustomDomainSites(this IApplicationBuilder app)
    {
        return app.Use(async (http, next) =>
        {
            var host = http.Request.Host.Host.ToLowerInvariant();
            var path = http.Request.Path.Value ?? "/";
            var opt0 = http.RequestServices.GetRequiredService<IOptions<WebMakerOptions>>().Value;
            var adminHost = Uri.TryCreate(opt0.PublicBaseUrl, UriKind.Absolute, out var bu) ? bu.Host.ToLowerInvariant() : "";
            if (host is "localhost" or "127.0.0.1" || host == adminHost || path.StartsWith("/api") || path.StartsWith("/s/") || path.StartsWith("/assets"))
            {
                await next();
                return;
            }
            var db = http.RequestServices.GetRequiredService<AppDbContext>();
            var bare = host.StartsWith("www.") ? host[4..] : host;
            var site = await db.Sites.FirstOrDefaultAsync(s => s.CustomDomain != null && (s.CustomDomain == host || s.CustomDomain == bare) && s.Status == SiteStatus.Live);
            if (site == null) { await next(); return; }

            var opt = http.RequestServices.GetRequiredService<IOptions<WebMakerOptions>>().Value;
            if (HttpMethods.IsPost(http.Request.Method) && path == "/contact")
            {
                await SaveSubmissionAsync(db, site, http.Request);
                http.Response.Redirect("/?sent=1#kontakt");
                return;
            }
            if (path != "/") { http.Response.Redirect("/"); return; }
            await TrackViewAsync(db, site, http, false);
            var html = SiteRenderer.Render(SiteContent.FromJson(site.ContentJson), Ctx(site, opt, http.Request.Query["sent"] == "1", false, "/contact"));
            http.Response.ContentType = "text/html; charset=utf-8";
            await http.Response.WriteAsync(html);
        });
    }

    private static IResult Html(Site s, WebMakerOptions opt, bool sent, bool preview)
        => Results.Content(SiteRenderer.Render(SiteContent.FromJson(s.ContentJson), Ctx(s, opt, sent, preview, null)), "text/html; charset=utf-8");

    private static RenderContext Ctx(Site s, WebMakerOptions opt, bool sent, bool preview, string? formPath)
        => new(s.Slug, s.Status, opt.PublicBaseUrl, opt.Seller.Name, opt.Seller.Company, opt.Seller.Phone, sent, preview, formPath);

    private static async Task TrackViewAsync(AppDbContext db, Site s, HttpContext http, bool isInternal)
    {
        if (isInternal) return;
        var ua = http.Request.Headers.UserAgent.ToString().ToLowerInvariant();
        // Link-forhåndsvisninger fra sms/messenger tæller ikke som besøg
        if (ua.Contains("bot") || ua.Contains("facebookexternalhit") || ua.Contains("whatsapp") || ua.Contains("preview") || ua.Contains("crawler") || ua.Contains("slack")) return;
        var notify = s.LastViewedAt == null || s.LastViewedAt < DateTime.UtcNow.AddMinutes(-30);
        s.Views++;
        s.LastViewedAt = DateTime.UtcNow;
        if (notify)
            db.Activities.Add(new Activity { BusinessId = s.BusinessId, Type = ActivityType.SiteViewed, Text = $"Siden /s/{s.Slug} blev åbnet" });
        await db.SaveChangesAsync();
    }

    private static async Task SaveSubmissionAsync(AppDbContext db, Site s, HttpRequest req)
    {
        if (!req.HasFormContentType) return;
        var form = await req.ReadFormAsync();
        if (!string.IsNullOrEmpty(form["website"])) return; // honeypot
        string Clip(string? v, int n) => (v ?? "").Trim() is var t && t.Length > n ? t[..n] : (v ?? "").Trim();
        var name = Clip(form["name"], 200);
        var message = Clip(form["message"], 4000);
        if (name.Length == 0 || message.Length == 0) return;
        db.ContactSubmissions.Add(new ContactSubmission
        {
            SiteId = s.Id,
            Name = name,
            Email = Clip(form["email"], 200) is { Length: > 0 } e ? e : null,
            Phone = Clip(form["phone"], 40) is { Length: > 0 } p ? p : null,
            Message = message
        });
        db.Activities.Add(new Activity { BusinessId = s.BusinessId, Type = ActivityType.Note, Text = $"Ny besked via kontaktformular fra {name}" });
        await db.SaveChangesAsync();
    }
}
