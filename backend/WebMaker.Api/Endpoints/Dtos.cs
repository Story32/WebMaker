using WebMaker.Api.Data;
using WebMaker.Api.Services.Sites;

namespace WebMaker.Api.Endpoints;

public record FacetItem(string Value, string Label, int Count, string? Region);

/// <summary>"Søg" på Find kunder: hvor og hvad der skal hentes fra kilderne.</summary>
public record SearchFetchRequest(List<string>? Regions, List<string>? Cities, List<string>? Categories);

public record PagedResult<T>(List<T> Items, int Total, int Page, int PageSize);

public record BusinessListItem(
    int Id, string Name, string Category, string? IndustryText, string? City, string? PostalCode, string? Region, string? Phone,
    WebsiteStatus WebsiteStatus, PipelineStatus PipelineStatus, int LeadScore, decimal? SuggestedSetupPrice,
    decimal? SuggestedMonthlyPrice, int? Employees, decimal? GrossProfit, bool AdProtected, DateTime? NextFollowUp,
    DateTime? LastContactedAt, bool HasSite, string? Cvr, string? WebsiteCheckNote, int? WebsiteMatchScore, string? ExcludedReason)
{
    public static BusinessListItem From(Business b, bool hasSite) => new(
        b.Id, b.Name, b.Category, b.IndustryText, b.City, b.PostalCode, b.Region, b.Phone, b.WebsiteStatus, b.PipelineStatus, b.LeadScore,
        b.SuggestedSetupPrice, b.SuggestedMonthlyPrice, b.Employees, b.GrossProfit, b.AdProtected, b.NextFollowUp, b.LastContactedAt, hasSite, b.Cvr, b.WebsiteCheckNote, b.WebsiteMatchScore, b.ExcludedReason);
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
    /// <summary>Medtag trods frasorteringsreglerne.</summary>
    public bool? ManualInclude { get; set; }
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
