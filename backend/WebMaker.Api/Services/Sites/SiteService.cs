using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WebMaker.Api.Data;
using WebMaker.Api.Services.Categories;

namespace WebMaker.Api.Services.Sites;

public class SiteService
{
    private readonly AppDbContext _db;
    private readonly SiteBuilder _builder;
    private readonly WebMakerOptions _opt;

    public SiteService(AppDbContext db, SiteBuilder builder, IOptions<WebMakerOptions> opt)
    {
        _db = db;
        _builder = builder;
        _opt = opt.Value;
    }

    public string PublicUrl(Site s) => !string.IsNullOrWhiteSpace(s.CustomDomain) && s.Status == SiteStatus.Live
        ? $"https://{s.CustomDomain}"
        : $"{_opt.PublicBaseUrl.TrimEnd('/')}/s/{s.Slug}";

    /// <summary>Opretter (eller genbruger) en side til virksomheden. Hurtig nok til at køre mens du har kunden i telefonen.</summary>
    public async Task<(Site Site, bool Created)> CreateForBusinessAsync(Business b, bool useAi, string? instruction = null, bool forceNew = false, CancellationToken ct = default)
    {
        if (!forceNew)
        {
            var existing = await _db.Sites.Where(s => s.BusinessId == b.Id).OrderByDescending(s => s.CreatedAt).FirstOrDefaultAsync(ct);
            if (existing != null) return (existing, false);
        }

        var content = await _builder.BuildAsync(b, useAi, instruction, ct);
        var site = new Site
        {
            BusinessId = b.Id,
            Business = b,
            Slug = await UniqueSlugAsync(b, ct),
            Template = b.Category,
            Theme = content.Layout,
            ContentJson = content.ToJson(),
            Status = SiteStatus.Draft,
        };
        _db.Sites.Add(site);
        _db.Activities.Add(new Activity { Business = b, BusinessId = b.Id, Type = ActivityType.SiteGenerated, Text = $"Side genereret: /s/{site.Slug}{(useAi ? " (AI-tekster)" : "")}" });
        return (site, true);
    }

    public async Task RegenerateAsync(Site site, Business b, bool useAi, string? instruction, bool keepEdits, CancellationToken ct = default)
    {
        var fresh = await _builder.BuildAsync(b, useAi, instruction, ct);
        if (keepEdits)
        {
            var old = SiteContent.FromJson(site.ContentJson);
            fresh.HeroImageUrl = old.HeroImageUrl;
            fresh.Gallery = old.Gallery;
            fresh.PrimaryColor = old.PrimaryColor;
            fresh.AccentColor = old.AccentColor;
            fresh.Layout = old.Layout;
            if (old.OpeningHours.Count > 0) fresh.OpeningHours = old.OpeningHours;
        }
        site.ContentJson = fresh.ToJson();
        site.Theme = fresh.Layout;
        site.UpdatedAt = DateTime.UtcNow;
    }

    private async Task<string> UniqueSlugAsync(Business b, CancellationToken ct)
    {
        var baseSlug = CategoryCatalog.Slugify(CategoryCatalog.DisplayName(b.Name), 50);
        var candidates = new List<string> { baseSlug };
        if (!string.IsNullOrWhiteSpace(b.City)) candidates.Add($"{baseSlug}-{CategoryCatalog.Slugify(b.City, 30)}");
        foreach (var c in candidates)
            if (!await _db.Sites.AnyAsync(s => s.Slug == c, ct)) return c;
        for (var i = 2; i < 1000; i++)
        {
            var c = $"{candidates[^1]}-{i}";
            if (!await _db.Sites.AnyAsync(s => s.Slug == c, ct)) return c;
        }
        return $"{baseSlug}-{Guid.NewGuid().ToString("N")[..6]}";
    }
}
