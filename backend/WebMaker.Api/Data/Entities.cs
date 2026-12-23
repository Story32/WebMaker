namespace WebMaker.Api.Data;

/// <summary>
/// Resultatet af hjemmesidetjekket. Fejl og manglende websøgning giver aldrig <see cref="NoWebsiteFound"/>.
/// Gemmes som tekst i databasen.
/// </summary>
public enum WebsiteStatus
{
    /// <summary>NOT_CHECKED – ikke tjekket endnu.</summary>
    NotChecked,
    /// <summary>WEBSITE_FOUND – en hjemmeside er verificeret som virksomhedens.</summary>
    WebsiteFound,
    /// <summary>NO_WEBSITE_FOUND – alle kilder (inkl. websøgning) er gennemgået uden fund.</summary>
    NoWebsiteFound,
    /// <summary>SOCIAL_ONLY – kun profiler på sociale medier/platforme.</summary>
    SocialOnly,
    /// <summary>UNCERTAIN – muligt fund uden entydigt match, eller websøgning ikke udført.</summary>
    Uncertain,
    /// <summary>CHECK_FAILED – netværks-/DNS-/søgefejl forhindrede en konklusion.</summary>
    CheckFailed,
    /// <summary>Kendt hjemmeside der ikke virker (parkeret, svarer ikke, domænet findes ikke) – også et lead.</summary>
    BrokenWebsite
}

public enum PipelineStatus
{
    New,
    NoAnswer,
    CallBack,
    Interested,
    Offered,
    Won,
    Lost,
    DoNotContact
}

public enum SiteStatus
{
    Draft,
    Live,
    Paused
}

public enum DealStatus
{
    Offered,
    Accepted,
    Active,
    Cancelled
}

public enum ActivityType
{
    Note,
    Call,
    Sms,
    Email,
    StatusChange,
    SiteGenerated,
    SiteViewed,
    DealChange,
    Enrichment
}

public class Business
{
    public int Id { get; set; }

    // Identity
    public string Name { get; set; } = "";
    public string? Cvr { get; set; }
    public string? PNumber { get; set; }
    public string? CompanyForm { get; set; }
    public DateTime? StartDate { get; set; }
    public bool IsActive { get; set; } = true;

    // Classification
    public string? IndustryCode { get; set; }
    public string? IndustryText { get; set; }
    /// <summary>Normalised category used for templates and pricing (fx "frisor", "restaurant").</summary>
    public string Category { get; set; } = "generic";

    // Location
    public string? Street { get; set; }
    public string? PostalCode { get; set; }
    public string? City { get; set; }
    public string? Municipality { get; set; }
    /// <summary>Region (Hovedstaden, Sjælland, Syddanmark, Midtjylland, Nordjylland) – udledes af kommune/postnummer.</summary>
    public string? Region { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    /// <summary>Hvornår adressen sidst blev slået op (geokodet). Sat ved både fund og ikke-fund, så vi ikke slår op igen og igen.</summary>
    public DateTime? GeocodedAt { get; set; }
    /// <summary>Hvor præcis placeringen er: "Kilde", "Adresse", "Vej", "Postnummer" eller "Ikke fundet".</summary>
    public string? GeocodeNote { get; set; }

    // Contact
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Website { get; set; }
    public string? FacebookUrl { get; set; }
    public string? InstagramUrl { get; set; }
    public string? OpeningHours { get; set; }

    /// <summary>Reklamebeskyttet i CVR. Må ikke kontaktes med markedsføring.</summary>
    public bool AdProtected { get; set; }

    // Website check
    public WebsiteStatus WebsiteStatus { get; set; } = WebsiteStatus.NotChecked;
    /// <summary>Begrundelsen for statussen (kort). Den fulde dokumentation ligger i <see cref="WebsiteCheckRun"/>.</summary>
    public string? WebsiteCheckNote { get; set; }
    public DateTime? WebsiteCheckedAt { get; set; }
    /// <summary>Matchscore (0-100) for den fundne/mulige hjemmeside.</summary>
    public int? WebsiteMatchScore { get; set; }

    // Kvalificering
    /// <summary>Sat når virksomheden er frasorteret (fx andelsboligforening). Skjules som standard i lister og kort.</summary>
    public string? ExcludedReason { get; set; }
    /// <summary>Medtag trods frasorteringsreglerne (sat manuelt).</summary>
    public bool ManualInclude { get; set; }

    // Size & economy (latest)
    public int? Employees { get; set; }
    public string? EmployeesInterval { get; set; }
    public decimal? GrossProfit { get; set; }
    public decimal? Revenue { get; set; }
    public decimal? NetProfit { get; set; }
    public decimal? Equity { get; set; }
    public int? FinancialYear { get; set; }
    public DateTime? FinancialsCheckedAt { get; set; }

    // Sales estimate (cached, recomputed on change)
    public int LeadScore { get; set; }
    public decimal? SuggestedSetupPrice { get; set; }
    public decimal? SuggestedMonthlyPrice { get; set; }

    // CRM
    public PipelineStatus PipelineStatus { get; set; } = PipelineStatus.New;
    public DateTime? NextFollowUp { get; set; }
    public DateTime? LastContactedAt { get; set; }
    public string? ContactPerson { get; set; }
    public bool ConsentToEmail { get; set; }

    // Source
    public string Source { get; set; } = "manual";
    public string? SourceId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public List<Activity> Activities { get; set; } = new();
    public List<Site> Sites { get; set; } = new();
    public List<Deal> Deals { get; set; } = new();
    public List<FinancialReport> FinancialReports { get; set; } = new();
}

public class FinancialReport
{
    public int Id { get; set; }
    public int BusinessId { get; set; }
    public Business? Business { get; set; }
    public int Year { get; set; }
    public DateTime? PeriodStart { get; set; }
    public DateTime? PeriodEnd { get; set; }
    public decimal? Revenue { get; set; }
    public decimal? GrossProfit { get; set; }
    public decimal? NetProfit { get; set; }
    public decimal? Equity { get; set; }
    public int? Employees { get; set; }
    public string? SourceUrl { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Activity
{
    public int Id { get; set; }
    public int BusinessId { get; set; }
    public Business? Business { get; set; }
    public ActivityType Type { get; set; }
    public string Text { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Site
{
    public int Id { get; set; }
    public int BusinessId { get; set; }
    public Business? Business { get; set; }
    public string Slug { get; set; } = "";
    public string Template { get; set; } = "generic";
    public string Theme { get; set; } = "default";
    /// <summary>Serialised <see cref="Services.Sites.SiteContent"/>.</summary>
    public string ContentJson { get; set; } = "{}";
    public SiteStatus Status { get; set; } = SiteStatus.Draft;
    public string? CustomDomain { get; set; }
    public int Views { get; set; }
    public DateTime? LastViewedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PublishedAt { get; set; }

    public List<ContactSubmission> Submissions { get; set; } = new();
}

public class ContactSubmission
{
    public int Id { get; set; }
    public int SiteId { get; set; }
    public Site? Site { get; set; }
    public string Name { get; set; } = "";
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string Message { get; set; } = "";
    public bool Handled { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Deal
{
    public int Id { get; set; }
    public int BusinessId { get; set; }
    public Business? Business { get; set; }
    public int? SiteId { get; set; }
    public decimal SetupPrice { get; set; }
    public decimal MonthlyPrice { get; set; }
    public DealStatus Status { get; set; } = DealStatus.Offered;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? AcceptedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string? Notes { get; set; }
}

public class ImportJob
{
    public int Id { get; set; }
    public string Source { get; set; } = "";
    public string Query { get; set; } = "";
    public string Status { get; set; } = "Queued";
    public int Found { get; set; }
    public int Created { get; set; }
    public int Updated { get; set; }
    public int WithoutWebsite { get; set; }
    /// <summary>Antal frasorteret af kvalificeringsreglerne (foreninger o.l.).</summary>
    public int Excluded { get; set; }
    public string? Error { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? FinishedAt { get; set; }
}

/// <summary>Ét hjemmesidetjek med fuld dokumentation: kilder, domæner, søgninger, kandidater, score og begrundelse.</summary>
public class WebsiteCheckRun
{
    public int Id { get; set; }
    public int BusinessId { get; set; }
    public Business? Business { get; set; }
    public DateTime CheckedAt { get; set; } = DateTime.UtcNow;
    public WebsiteStatus Status { get; set; }
    public string? Url { get; set; }
    public int? MatchScore { get; set; }
    public string Reason { get; set; } = "";
    /// <summary>"Done", "NotConfigured", "BudgetExhausted", "Failed" eller "NotNeeded".</summary>
    public string WebSearch { get; set; } = "NotNeeded";
    public int DurationMs { get; set; }
    /// <summary>Serialiseret <see cref="Services.WebsiteCheck.WebsiteEvidence"/>. Indeholder kun egne data (ingen titler/uddrag fra søgemaskinen).</summary>
    public string EvidenceJson { get; set; } = "{}";
}

/// <summary>Forbrug af betalte/begrænsede API'er pr. periode (fx Brave pr. måned, cvrapi.dk pr. dag).</summary>
public class ApiUsage
{
    public int Id { get; set; }
    public string Provider { get; set; } = "";
    public string Period { get; set; } = "";
    public int Count { get; set; }
}
