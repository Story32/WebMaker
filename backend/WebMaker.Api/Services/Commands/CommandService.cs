using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using WebMaker.Api.Data;
using WebMaker.Api.Services.Categories;
using WebMaker.Api.Services.Sites;
using WebMaker.Api.Services.Sources;

namespace WebMaker.Api.Services.Commands;

public record ParsedCommand(string Raw, string NameQuery, string? CategoryKey, string? City, bool ForceNew, bool UseAi, List<string> Tokens);

public static class CommandParser
{
    private static readonly Regex Prefix = new(
        @"^\s*(?:(?:lav|byg|opret|generer|generér|make|create)\s+)?(?:(?:en|et|ny|nyt|new|a)\s+)*(?:website|hjemmeside|webside|side|site|web)?\s*(?:til|for|to)?\s+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static ParsedCommand Parse(string text)
    {
        var raw = (text ?? "").Trim();
        var t = raw;
        var forceNew = Regex.IsMatch(t, @"\b(ny|nyt|new|igen)\b", RegexOptions.IgnoreCase) && Regex.IsMatch(t, @"^\s*(lav|byg|opret|generer)\s+(en\s+)?(ny|nyt)\b", RegexOptions.IgnoreCase);
        var useAi = Regex.IsMatch(t, @"\bmed\s+ai\b|\bwith\s+ai\b", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"\b(med|with)\s+ai\b", "", RegexOptions.IgnoreCase);

        var m = Prefix.Match(t + " ");
        if (m.Success && m.Length > 0 && Regex.IsMatch(m.Value, @"\b(lav|byg|opret|generer|generér|make|create|website|hjemmeside|webside|side|site|til|for)\b", RegexOptions.IgnoreCase))
            t = (t + " ")[m.Length..].Trim();

        string? city = null;
        var cityMatch = Regex.Match(t, @"\s+(?:i|in|fra|på)\s+([\p{L}\- ]{2,40})$", RegexOptions.IgnoreCase);
        if (cityMatch.Success)
        {
            city = cityMatch.Groups[1].Value.Trim();
            t = t[..cityMatch.Index].Trim();
        }

        var (cat, word) = CategoryCatalog.FindKeyword(t);
        var tokens = CategoryCatalog.Normalize(t).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        return new ParsedCommand(raw, t, cat?.Key, city, forceNew, useAi, tokens);
    }
}

public class CommandCandidate
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? City { get; set; }
    public string? Phone { get; set; }
    public string Category { get; set; } = "";
    public string WebsiteStatus { get; set; } = "";
    public int Score { get; set; }
}

public class CommandResult
{
    public bool Ok { get; set; }
    public string Message { get; set; } = "";
    public int? BusinessId { get; set; }
    public string? BusinessName { get; set; }
    public string? Phone { get; set; }
    public int? SiteId { get; set; }
    public string? Url { get; set; }
    public bool SiteCreated { get; set; }
    public bool BusinessCreated { get; set; }
    public bool AdProtected { get; set; }
    public List<CommandCandidate> Candidates { get; set; } = new();
}

public class CommandRequest
{
    public string Text { get; set; } = "";
    public int? BusinessId { get; set; }
    public bool? UseAi { get; set; }
    public bool? ForceNew { get; set; }
}

/// <summary>"lav website til frisør carl" → finder virksomheden, bygger siden og returnerer et link, du kan sende med det samme.</summary>
public class CommandService
{
    private readonly AppDbContext _db;
    private readonly SiteService _sites;
    private readonly BusinessService _businesses;
    private readonly CvrApiDkClient _cvrApi;
    private readonly ILogger<CommandService> _log;

    public CommandService(AppDbContext db, SiteService sites, BusinessService businesses, CvrApiDkClient cvrApi, ILogger<CommandService> log)
    {
        _db = db;
        _sites = sites;
        _businesses = businesses;
        _cvrApi = cvrApi;
        _log = log;
    }

    public async Task<CommandResult> ExecuteAsync(CommandRequest req, CancellationToken ct = default)
    {
        var parsed = CommandParser.Parse(req.Text);
        var useAi = req.UseAi ?? parsed.UseAi;
        var forceNew = req.ForceNew ?? parsed.ForceNew;

        Business? b = null;
        var businessCreated = false;

        if (req.BusinessId.HasValue)
            b = await _db.Businesses.FirstOrDefaultAsync(x => x.Id == req.BusinessId.Value, ct);
        else
        {
            if (parsed.Tokens.Count == 0)
                return new CommandResult { Message = "Skriv fx: lav website til frisør carl" };

            var matches = await FindAsync(parsed, ct);
            if (matches.Count == 1 || (matches.Count > 1 && matches[0].Score >= matches[1].Score + 2))
                b = await _db.Businesses.FirstAsync(x => x.Id == matches[0].Id, ct);
            else if (matches.Count > 1)
                return new CommandResult { Message = $"Fandt {matches.Count} mulige virksomheder – vælg den rigtige.", Candidates = matches.Take(8).ToList() };
            else
            {
                // Ikke i databasen – slå op i CVR (cvrapi.dk)
                try
                {
                    var raw = await _cvrApi.SearchAsync(parsed.City == null ? parsed.NameQuery : $"{parsed.NameQuery} {parsed.City}", ct)
                              ?? (parsed.City != null ? await _cvrApi.SearchAsync(parsed.NameQuery, ct) : null);
                    if (raw != null)
                    {
                        (b, businessCreated) = await _businesses.UpsertAsync(raw, ct);
                        await _db.SaveChangesAsync(ct);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _log.LogWarning(ex, "CVR-opslag fejlede for {Query}", parsed.NameQuery);
                }
            }
        }

        if (b == null)
            return new CommandResult { Message = $"Kunne ikke finde \"{parsed.NameQuery}\". Opret virksomheden manuelt eller importér området først." };

        var (site, created) = await _sites.CreateForBusinessAsync(b, useAi, null, forceNew, ct);
        await _db.SaveChangesAsync(ct);

        return new CommandResult
        {
            Ok = true,
            Message = created ? $"Side lavet til {b.Name}" : $"{b.Name} har allerede en side – her er linket",
            BusinessId = b.Id,
            BusinessName = b.Name,
            Phone = b.Phone,
            SiteId = site.Id,
            Url = _sites.PublicUrl(site),
            SiteCreated = created,
            BusinessCreated = businessCreated,
            AdProtected = b.AdProtected,
        };
    }

    private async Task<List<CommandCandidate>> FindAsync(ParsedCommand p, CancellationToken ct)
    {
        var catKey = p.CategoryKey;
        var catWords = catKey == null ? new HashSet<string>() : CategoryCatalog.Get(catKey).Keywords.Select(CategoryCatalog.Normalize).ToHashSet();
        var nameTokens = p.Tokens.Where(t => !catWords.Contains(t)).ToList();
        var searchTokens = nameTokens.Count > 0 ? nameTokens : p.Tokens;
        var longest = searchTokens.OrderByDescending(t => t.Length).First();

        // Grovsøgning i databasen på det længste ord, finsortering i hukommelsen (virker ens på SQL Server og SQLite)
        var upper = longest.ToUpperInvariant();
        var capital = char.ToUpperInvariant(longest[0]) + longest.Substring(1);
        var q = _db.Businesses.Where(b => b.Name.Contains(longest) || b.Name.Contains(upper) || b.Name.Contains(capital));
        if (p.City != null) q = q.Where(b => b.City != null);
        var rows = await q.OrderByDescending(b => b.LeadScore).Take(300).ToListAsync(ct);

        var result = new List<CommandCandidate>();
        foreach (var b in rows)
        {
            var nameNorm = " " + CategoryCatalog.Normalize(b.Name) + " ";
            var score = 0;
            foreach (var t in searchTokens)
                if (nameNorm.Contains(" " + t + " ")) score += 3;
                else if (nameNorm.Contains(t)) score += 1;
                else score -= 2;
            if (catKey != null && b.Category == catKey) score += 2;
            if (catKey != null && p.Tokens.Any(t => catWords.Contains(t) && nameNorm.Contains(t))) score += 1;
            if (p.City != null)
            {
                var c = CategoryCatalog.Normalize(p.City);
                if (b.City != null && CategoryCatalog.Normalize(b.City).Contains(c)) score += 3; else score -= 3;
            }
            if (score <= 0) continue;
            result.Add(new CommandCandidate
            {
                Id = b.Id, Name = b.Name, City = b.City, Phone = b.Phone, Category = b.Category,
                WebsiteStatus = b.WebsiteStatus.ToString(), Score = score
            });
        }
        return result.OrderByDescending(r => r.Score).ThenBy(r => r.Name.Length).ToList();
    }
}
