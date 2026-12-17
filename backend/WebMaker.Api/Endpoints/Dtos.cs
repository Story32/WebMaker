using WebMaker.Api.Data;
using WebMaker.Api.Services.Sites;

namespace WebMaker.Api.Endpoints;

public record PagedResult<T>(List<T> Items, int Total, int Page, int PageSize);

public record BusinessListItem(
    int Id, string Name, string Category, string? IndustryText, string? City, string? PostalCode, string? Phone,
    WebsiteStatus WebsiteStatus, PipelineStatus PipelineStatus, int LeadScore, decimal? SuggestedSetupPrice,
    decimal? SuggestedMonthlyPrice, int? Employees, decimal? GrossProfit, bool AdProtected, DateTime? NextFollowUp,
    DateTime? LastContactedAt, bool HasSite, string? Cvr)
{
    public static BusinessListItem From(Business b, bool hasSite) => new(
        b.Id, b.Name, b.Category, b.IndustryText, b.City, b.PostalCode, b.Phone, b.WebsiteStatus, b.PipelineStatus, b.LeadScore,
        b.SuggestedSetupPrice, b.SuggestedMonthlyPrice, b.Employees, b.GrossProfit, b.AdProtected, b.NextFollowUp, b.LastContactedAt, hasSite, b.Cvr);
}

/// <summary>Filtre fra "Find kunder" – bruges både af listen og kortet, så de viser det samme.</summary>
public class BusinessFilter
{
    public string? Q { get; set; }
    public string? Category { get; set; }
    public string? WebsiteStatus { get; set; }
    public string? Pipeline { get; set; }
    public string? Postal { get; set; }
    public string? City { get; set; }
    public int? MinScore { get; set; }
    public bool? HasPhone { get; set; }
    public bool? ProspectsOnly { get; set; }
    public bool? FollowUpDue { get; set; }
    public string? Sort { get; set; }

    public IQueryable<Business> Apply(IQueryable<Business> query)
    {
        if (!string.IsNullOrWhiteSpace(Q))
        {
            var term = Q.Trim();
            var digits = new string(term.Where(char.IsDigit).ToArray());
            query = query.Where(b => b.Name.Contains(term) || (b.City != null && b.City.Contains(term)) || (b.Cvr != null && digits.Length >= 4 && b.Cvr.Contains(digits)) || (b.Phone != null && digits.Length >= 4 && b.Phone.Replace(" ", "").Contains(digits)));
        }
        if (!string.IsNullOrWhiteSpace(Category)) query = query.Where(b => b.Category == Category);
        if (!string.IsNullOrWhiteSpace(WebsiteStatus))
        {
            var statuses = WebsiteStatus.Split(',').Select(s => Enum.TryParse<Data.WebsiteStatus>(s, true, out var v) ? v : (Data.WebsiteStatus?)null).Where(v => v.HasValue).Select(v => v!.Value).ToList();
            if (statuses.Count > 0) query = query.Where(b => statuses.Contains(b.WebsiteStatus));
        }
        if (!string.IsNullOrWhiteSpace(Pipeline))
        {
            var statuses = Pipeline.Split(',').Select(s => Enum.TryParse<PipelineStatus>(s, true, out var v) ? v : (PipelineStatus?)null).Where(v => v.HasValue).Select(v => v!.Value).ToList();
            if (statuses.Count > 0) query = query.Where(b => statuses.Contains(b.PipelineStatus));
        }
        if (!string.IsNullOrWhiteSpace(Postal))
        {
            var parts = Postal.Split('-', StringSplitOptions.TrimEntries);
            if (parts.Length == 2) query = query.Where(b => b.PostalCode != null && string.Compare(b.PostalCode, parts[0]) >= 0 && string.Compare(b.PostalCode, parts[1]) <= 0);
            else
            {
                var postal = Postal.Trim();
                query = query.Where(b => b.PostalCode == postal);
            }
        }
        if (!string.IsNullOrWhiteSpace(City))
        {
            var city = City.Trim();
            query = query.Where(b => b.City != null && b.City.Contains(city));
        }
        if (MinScore.HasValue)
        {
            var min = MinScore.Value;
            query = query.Where(b => b.LeadScore >= min);
        }
        if (HasPhone == true) query = query.Where(b => b.Phone != null && b.Phone != "");
        if (ProspectsOnly == true)
            query = query.Where(b => !b.AdProtected && b.IsActive
                && (b.WebsiteStatus == Data.WebsiteStatus.None || b.WebsiteStatus == Data.WebsiteStatus.SocialOnly || b.WebsiteStatus == Data.WebsiteStatus.BrokenWebsite || b.WebsiteStatus == Data.WebsiteStatus.Unknown)
                && b.PipelineStatus != PipelineStatus.DoNotContact && b.PipelineStatus != PipelineStatus.Won && b.PipelineStatus != PipelineStatus.Lost);
        if (FollowUpDue == true)
        {
            var end = DateTime.UtcNow.Date.AddDays(1);
            query = query.Where(b => b.NextFollowUp != null && b.NextFollowUp < end);
        }
        return query;
    }
}

public record MapPoint(
    int Id, string Name, double Lat, double Lon, string Category, WebsiteStatus WebsiteStatus, PipelineStatus PipelineStatus,
    int LeadScore, string? Phone, string? Street, string? PostalCode, string? City, bool AdProtected, bool HasSite, string? Precision);

/// <param name="Pending">Har adresse, men er ikke slået op endnu.</param>
/// <param name="Unplaceable">Mangler adresse, eller adressen kunne ikke findes.</param>
/// <param name="Truncated">Flere placerede end der blev sendt (vis færre ved at filtrere).</param>
public record MapResult(List<MapPoint> Points, int Total, int Located, int Pending, int Unplaceable, bool Truncated);

public class BusinessUpdate
{
    public string? Name { get; set; }
    public string? Category { get; set; }
    public string? Cvr { get; set; }
    public string? Street { get; set; }
    public string? PostalCode { get; set; }
    public string? City { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Website { get; set; }
    public string? FacebookUrl { get; set; }
    public string? InstagramUrl { get; set; }
    public string? OpeningHours { get; set; }
    public string? ContactPerson { get; set; }
    public bool? ConsentToEmail { get; set; }
    public bool? AdProtected { get; set; }
    public int? Employees { get; set; }
    public WebsiteStatus? WebsiteStatus { get; set; }
}

public class ActivityCreate
{
    public ActivityType Type { get; set; } = ActivityType.Note;
    public string Text { get; set; } = "";
    public PipelineStatus? PipelineStatus { get; set; }
    public DateTime? NextFollowUp { get; set; }
    public bool ClearFollowUp { get; set; }
}

public class GenerateSiteRequest
{
    public bool UseAi { get; set; }
    public string? Instruction { get; set; }
    public bool ForceNew { get; set; }
}

public class SiteUpdate
{
    public SiteContent? Content { get; set; }
    public SiteStatus? Status { get; set; }
    public string? CustomDomain { get; set; }
}

public class RegenerateRequest
{
    public bool UseAi { get; set; }
    public string? Instruction { get; set; }
    public bool KeepEdits { get; set; } = true;
}

public class DealCreate
{
    public decimal SetupPrice { get; set; }
    public decimal MonthlyPrice { get; set; }
    public int? SiteId { get; set; }
    public DealStatus Status { get; set; } = DealStatus.Offered;
    public string? Notes { get; set; }
}

public class DealUpdate
{
    public decimal? SetupPrice { get; set; }
    public decimal? MonthlyPrice { get; set; }
    public DealStatus? Status { get; set; }
    public string? Notes { get; set; }
}

public record LoginRequest(string Password);
