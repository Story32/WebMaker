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
