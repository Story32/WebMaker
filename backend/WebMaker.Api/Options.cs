namespace WebMaker.Api;

public class WebMakerOptions
{
    /// <summary>Public base URL used in links you send to customers, fx https://webmaker.dk</summary>
    public string PublicBaseUrl { get; set; } = "http://localhost:5012";
    public string AdminPassword { get; set; } = "";
    public SellerOptions Seller { get; set; } = new();
    public CvrOptions Cvr { get; set; } = new();
    public AiOptions Ai { get; set; } = new();
    public PricingOptions Pricing { get; set; } = new();
    public GeocodingOptions Geocoding { get; set; } = new();
    public VerificationOptions Verification { get; set; } = new();
}

/// <summary>Hjemmesidetjek og kvalificering af leads. Alle lister kan overskrives i appsettings (WebMaker:Verification).</summary>
public class VerificationOptions
{
    /// <summary>DNS-over-HTTPS-servere (JSON-API). Bruges i stedet for internetudbyderens DNS, som kan "kapre" ikke-eksisterende domæner.</summary>
    public List<string>? DohServers { get; set; }
    public IReadOnlyList<string> EffectiveDohServers => DohServers is { Count: > 0 } ? DohServers : new[] { "https://cloudflare-dns.com/dns-query", "https://dns.google/resolve" };

    /// <summary>Mindste matchscore for at et website regnes som virksomhedens (kræver desuden et entydigt match: CVR, telefon, adresse, e-mail eller placering).</summary>
    public int VerifiedScore { get; set; } = 60;
    /// <summary>Score fra hvilken et website vises som "usikkert" (muligt match, tjek manuelt).</summary>
    public int UncertainScore { get; set; } = 30;
    /// <summary>"Ingen hjemmeside fundet" kræver at websøgning er udført. Uden websøgning bliver resultatet "Usikker".</summary>
    public bool RequireWebSearchForNoWebsite { get; set; } = true;
    /// <summary>
    /// "Ingen hjemmeside fundet" gives kun med fuld sikkerhed: alle websøgninger gennemført, mindst
    /// <see cref="MinSearchesForNoWebsite"/> uafhængige søgninger, ingen fejlede DNS-opslag og (valgfrit) virksomheden fundet i CVR.
    /// Ellers bliver resultatet "Usikker", som ikke vises på Find kunder.
    /// </summary>
    public bool StrictNoWebsite { get; set; } = true;
    public int MinSearchesForNoWebsite { get; set; } = 2;
    public bool RequireCvrForNoWebsite { get; set; } = true;
    /// <summary>Slå virksomheden op i CVR (cvrapi.dk) for at kende den faktiske branche og selskabsform.</summary>
    public bool CvrMatch { get; set; } = true;
    /// <summary>cvrapi.dk er gratis, men har et lille dagligt loft.</summary>
    public int CvrDailyBudget { get; set; } = 40;
    public int MaxGuessedDomains { get; set; } = 8;
    /// <summary>Højst så mange sider hentes og vurderes pr. virksomhed (ud over kendt website og e-mail-domæne).</summary>
    public int MaxCandidatePages { get; set; } = 6;
    /// <summary>Ekstra katalog-/platformsdomæner, der ikke tæller som virksomhedens egen hjemmeside.</summary>
    public List<string>? ExtraDirectoryHosts { get; set; }
    public BraveSearchOptions Brave { get; set; } = new();
    public ExclusionOptions Exclusion { get; set; } = new();
}

/// <summary>Brave Search API. Nøglen læses fra miljøvariablen BRAVE_SEARCH_API_KEY.</summary>
public class BraveSearchOptions
{
    public string Endpoint { get; set; } = "https://api.search.brave.com/res/v1/web/search";
    public int MaxQueriesPerCheck { get; set; } = 4;
    /// <summary>Højst så mange søgninger pr. kalendermåned (tælles i databasen, så det holder på tværs af genstarter).</summary>
    public int MonthlyBudget { get; set; } = 1000;
    /// <summary>Mindste tid mellem to kald (Brave's laveste plan tillader 1 pr. sekund).</summary>
    public int MinIntervalMs { get; set; } = 1100;
    /// <summary>Kortvarig cache i hukommelsen (ikke i databasen) – Brave's vilkår tillader kun midlertidig lagring.</summary>
    public int CacheMinutes { get; set; } = 60;
    public int TimeoutSeconds { get; set; } = 10;
    public int ResultsPerQuery { get; set; } = 10;
}

public class ExclusionOptions
{
    public bool Enabled { get; set; } = true;
    /// <summary>Regex (uden forskel på store/små bogstaver) på virksomhedens navn.</summary>
    public List<ExclusionRule>? NameRules { get; set; }
    /// <summary>Starten af branchekoden (DB07, fx "682020" = udlejning af private andelsboliger).</summary>
    public List<ExclusionRule>? IndustryCodes { get; set; }
    /// <summary>Regex på branchebeskrivelsen.</summary>
    public List<ExclusionRule>? IndustryTexts { get; set; }
    /// <summary>Regex på selskabsformen fra CVR.</summary>
    public List<ExclusionRule>? CompanyForms { get; set; }
}

public class ExclusionRule
{
    public string Pattern { get; set; } = "";
    public string Reason { get; set; } = "";
    public ExclusionRule() { }
    public ExclusionRule(string pattern, string reason) { Pattern = pattern; Reason = reason; }
}

public class GeocodingOptions
{
    /// <summary>Nominatim-server. Den offentlige er gratis, men højst 1 opslag/sek. Kan skiftes til en egen eller betalt server.</summary>
    public string NominatimUrl { get; set; } = "https://nominatim.openstreetmap.org";
    public string UserAgent { get; set; } = "WebMaker/1.0 (salgsvaerktoej)";
    /// <summary>Valgfri kontakt-e-mail, som Nominatim beder om ved større mængder opslag.</summary>
    public string Email { get; set; } = "";
}

public class SellerOptions
{
    public string Name { get; set; } = "Dit navn";
    public string Company { get; set; } = "WebMaker";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
}

public class CvrOptions
{
    /// <summary>Erhvervsstyrelsens CVR "System-til-system" adgang (gratis, kræver ansøgning).</summary>
    public string BaseUrl { get; set; } = "http://distribution.virk.dk";
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    /// <summary>User-Agent til cvrapi.dk (kræves af tjenesten).</summary>
    public string CvrApiUserAgent { get; set; } = "WebMaker - lokal salgsværktøj";
    public bool HasSystemToSystem => !string.IsNullOrWhiteSpace(Username) && !string.IsNullOrWhiteSpace(Password);
}

public class AiOptions
{
    public string AnthropicApiKey { get; set; } = "";
    public string Model { get; set; } = "claude-sonnet-5-5";
    public bool Enabled => !string.IsNullOrWhiteSpace(AnthropicApiKey);
}

public class PricingOptions
{
    public decimal DefaultSetupPrice { get; set; } = 5000m;
    public decimal DefaultMonthlyPrice { get; set; } = 500m;
    public decimal MinSetupPrice { get; set; } = 3000m;
    public decimal MaxSetupPrice { get; set; } = 25000m;
}
