using WebMaker.Api.Data;

namespace WebMaker.Api.Endpoints;

/// <summary>
/// Filtre til virksomhedslisten. Lister angives kommasepareret i querystring, fx
/// ?regions=Hovedstaden,Sjælland&amp;excludeCities=København K&amp;categories=frisor,skonhed&amp;excludeCategories=butik
/// </summary>
public class BusinessFilter
{
    public string? Q { get; set; }
    public string? Category { get; set; }               // bagudkompatibel: én branche
    public string? Categories { get; set; }             // til: frisor,restaurant
    public string? ExcludeCategories { get; set; }      // fra
    public string? Regions { get; set; }                // til: Hovedstaden,Sjælland
    public string? ExcludeRegions { get; set; }         // fra
    public string? Cities { get; set; }                 // til: Odense C,Odense M
    public string? ExcludeCities { get; set; }          // fra
    public string? WebsiteStatus { get; set; }
    public string? Pipeline { get; set; }
    public string? Postal { get; set; }
    public string? City { get; set; }                   // fritekst (indeholder)
    public int? MinScore { get; set; }
    public bool? HasPhone { get; set; }
    public bool? ProspectsOnly { get; set; }
    public bool? FollowUpDue { get; set; }
    /// <summary>Frasorterede (foreninger o.l.): "hide" (standard), "include" eller "only".</summary>
    public string? Excluded { get; set; }
    public string? Sort { get; set; }
    // Nullable: med [AsParameters] bliver en ikke-nullable int en påkrævet parameter (400 uden ?page=), selv med en startværdi
    public int? Page { get; set; }
    public int? PageSize { get; set; }

    /// <summary>
    /// De eneste virksomheder, der vises: bekræftet uden hjemmeside (ingen fundet, eller kun sociale medier).
    /// Dem med hjemmeside, usikre og ikke tjekkede vises aldrig.
    /// </summary>
    public static readonly Data.WebsiteStatus[] Confirmed = { Data.WebsiteStatus.NoWebsiteFound, Data.WebsiteStatus.SocialOnly };

    public static List<string> Split(string? s)
        => string.IsNullOrWhiteSpace(s) ? new() : s.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToList();

    /// <summary>Anvender alle filtre. <paramref name="skip"/> ("region", "city", "category") udelader én dimension – bruges til facet-tællinger.</summary>
    public IQueryable<Business> Apply(IQueryable<Business> query, string? skip = null)
    {
        query = (Excluded ?? "hide").ToLowerInvariant() switch
        {
            "include" => query,
            "only" => query.Where(b => b.ExcludedReason != null),
            _ => query.Where(b => b.ExcludedReason == null),
        };

        if (!string.IsNullOrWhiteSpace(Q))
        {
            var term = Q.Trim();
            var digits = new string(term.Where(char.IsDigit).ToArray());
            query = query.Where(b => b.Name.Contains(term) || (b.City != null && b.City.Contains(term)) || (b.Cvr != null && digits.Length >= 4 && b.Cvr.Contains(digits)) || (b.Phone != null && digits.Length >= 4 && b.Phone.Replace(" ", "").Contains(digits)));
        }

        if (skip != "category")
        {
            var inc = Split(Categories);
            if (!string.IsNullOrWhiteSpace(Category)) inc.Add(Category.Trim());
            var exc = Split(ExcludeCategories);
            if (inc.Count > 0) query = query.Where(b => inc.Contains(b.Category));
            if (exc.Count > 0) query = query.Where(b => !exc.Contains(b.Category));
        }

        if (skip != "region")
        {
            var inc = Split(Regions);
            var exc = Split(ExcludeRegions);
            var includeUnknown = inc.Remove("Ukendt");
            var excludeUnknown = exc.Remove("Ukendt");
            if (inc.Count > 0 || includeUnknown) query = query.Where(b => (b.Region != null && inc.Contains(b.Region)) || (includeUnknown && b.Region == null));
            if (exc.Count > 0) query = query.Where(b => b.Region == null || !exc.Contains(b.Region));
            if (excludeUnknown) query = query.Where(b => b.Region != null);
        }

        if (skip != "city")
        {
            var inc = Split(Cities);
            var exc = Split(ExcludeCities);
            if (inc.Count > 0) query = query.Where(b => b.City != null && inc.Contains(b.City));
            if (exc.Count > 0) query = query.Where(b => b.City == null || !exc.Contains(b.City));
            if (!string.IsNullOrWhiteSpace(City)) { var c = City.Trim(); query = query.Where(b => b.City != null && b.City.Contains(c)); }
        }

        var websiteStatuses = Split(WebsiteStatus).Select(s => Enum.TryParse<Data.WebsiteStatus>(s, true, out var v) ? v : (Data.WebsiteStatus?)null).Where(v => v.HasValue).Select(v => v!.Value).ToList();
        // Kun virksomheder uden hjemmeside – altid. websiteStatus kan kun indsnævre inden for dem.
        var narrowed = websiteStatuses.Where(Confirmed.Contains).ToList();
        var allowed = narrowed.Count > 0 ? narrowed : Confirmed.ToList();
        query = query.Where(b => allowed.Contains(b.WebsiteStatus));
        if (!string.IsNullOrWhiteSpace(Pipeline))
        {
            var statuses = Split(Pipeline).Select(s => Enum.TryParse<PipelineStatus>(s, true, out var v) ? v : (PipelineStatus?)null).Where(v => v.HasValue).Select(v => v!.Value).ToList();
            if (statuses.Count > 0) query = query.Where(b => statuses.Contains(b.PipelineStatus));
        }
        if (!string.IsNullOrWhiteSpace(Postal))
        {
            var parts = Postal.Split('-', StringSplitOptions.TrimEntries);
            if (parts.Length == 2) query = query.Where(b => b.PostalCode != null && string.Compare(b.PostalCode, parts[0]) >= 0 && string.Compare(b.PostalCode, parts[1]) <= 0);
            else { var p = Postal.Trim(); query = query.Where(b => b.PostalCode == p); }
        }
        if (MinScore.HasValue) { var m = MinScore.Value; query = query.Where(b => b.LeadScore >= m); }
        if (HasPhone == true) query = query.Where(b => b.Phone != null && b.Phone != "");
        if (ProspectsOnly == true)
            query = query.Where(b => !b.AdProtected && b.IsActive
                && (b.WebsiteStatus == Data.WebsiteStatus.NoWebsiteFound || b.WebsiteStatus == Data.WebsiteStatus.SocialOnly || b.WebsiteStatus == Data.WebsiteStatus.BrokenWebsite)
                && b.PipelineStatus != PipelineStatus.DoNotContact && b.PipelineStatus != PipelineStatus.Won && b.PipelineStatus != PipelineStatus.Lost);
        if (FollowUpDue == true)
        {
            var end = DateTime.UtcNow.Date.AddDays(1);
            query = query.Where(b => b.NextFollowUp != null && b.NextFollowUp < end);
        }
        return query;
    }

    public IQueryable<Business> Sorted(IQueryable<Business> query) => Sort switch
    {
        "name" => query.OrderBy(b => b.Name),
        "newest" => query.OrderByDescending(b => b.CreatedAt),
        "followup" => query.OrderBy(b => b.NextFollowUp == null).ThenBy(b => b.NextFollowUp),
        "price" => query.OrderByDescending(b => b.SuggestedSetupPrice).ThenByDescending(b => b.LeadScore),
        "contacted" => query.OrderByDescending(b => b.LastContactedAt),
        "region" => query.OrderBy(b => b.Region == null).ThenBy(b => b.Region).ThenBy(b => b.City).ThenByDescending(b => b.LeadScore),
        "city" => query.OrderBy(b => b.City == null).ThenBy(b => b.City).ThenByDescending(b => b.LeadScore),
        "postal" => query.OrderBy(b => b.PostalCode == null).ThenBy(b => b.PostalCode).ThenByDescending(b => b.LeadScore),
        "category" => query.OrderBy(b => b.Category).ThenByDescending(b => b.LeadScore),
        _ => query.OrderByDescending(b => b.LeadScore).ThenBy(b => b.Name)
    };
}
