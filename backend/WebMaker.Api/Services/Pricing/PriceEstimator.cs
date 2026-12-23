using WebMaker.Api.Data;
using WebMaker.Api.Services.Categories;

namespace WebMaker.Api.Services.Pricing;

public record PriceFactor(string Label, string Effect);

public record PriceEstimate(
    decimal SetupLow,
    decimal SetupRecommended,
    decimal SetupHigh,
    decimal Monthly,
    int LeadScore,
    string SizeLabel,
    string Summary,
    List<PriceFactor> Factors,
    List<string> ScoreReasons,
    List<string> Warnings);

/// <summary>
/// Vurderer hvad et website realistisk kan sælges for til en given virksomhed,
/// og hvor interessant virksomheden er som lead (0-100).
/// Tallene er tommelfingerregler – justér dem i appsettings (Pricing) og efter erfaring.
/// </summary>
public class PriceEstimator
{
    private readonly PricingOptions _opt;
    public PriceEstimator(Microsoft.Extensions.Options.IOptions<WebMakerOptions> opt) => _opt = opt.Value.Pricing;
    public PriceEstimator(PricingOptions opt) => _opt = opt;

    public PriceEstimate Estimate(Business b)
    {
        var cat = CategoryCatalog.Get(b.Category);
        var factors = new List<PriceFactor>();
        var warnings = new List<string>();

        // Udgangspunkt: din standardpris vægtet med branchens typiske niveau
        var basePrice = (_opt.DefaultSetupPrice + cat.BaseSetupPrice) / 2m;
        factors.Add(new($"Branche: {cat.Label}", $"udgangspunkt {Kr(basePrice)}"));

        // Størrelse (ansatte)
        decimal sizeMult;
        string sizeLabel;
        var emp = b.Employees;
        if (emp == null) { sizeMult = 1.0m; sizeLabel = "Ukendt størrelse"; }
        else if (emp <= 1) { sizeMult = 0.85m; sizeLabel = "Enkeltperson"; }
        else if (emp <= 4) { sizeMult = 1.0m; sizeLabel = "Lille (2-4 ansatte)"; }
        else if (emp <= 9) { sizeMult = 1.25m; sizeLabel = "Mindre (5-9 ansatte)"; }
        else if (emp <= 19) { sizeMult = 1.5m; sizeLabel = "Mellem (10-19 ansatte)"; }
        else if (emp <= 49) { sizeMult = 1.9m; sizeLabel = "Større (20-49 ansatte)"; }
        else { sizeMult = 2.4m; sizeLabel = "Stor (50+ ansatte)"; }
        if (emp != null) factors.Add(new($"Ansatte: {b.EmployeesInterval ?? emp.ToString()}", Pct(sizeMult)));

        // Økonomi (bruttofortjeneste er det bedste mål for små danske selskaber)
        var econMult = 1.0m;
        var gp = b.GrossProfit ?? (b.Revenue.HasValue ? b.Revenue * 0.4m : null);
        if (gp != null)
        {
            econMult = gp switch
            {
                < 0 => 0.7m,
                < 300_000 => 0.85m,
                < 1_000_000 => 1.0m,
                < 3_000_000 => 1.2m,
                < 10_000_000 => 1.45m,
                _ => 1.7m
            };
            factors.Add(new($"Bruttofortjeneste {Kr(gp.Value)} ({b.FinancialYear})", Pct(econMult)));
            if (b.NetProfit is < 0) { econMult *= 0.9m; factors.Add(new("Underskud seneste år", "-10 %")); warnings.Add("Virksomheden havde underskud – vær forsigtig med prisen og betalingsevnen."); }
            if (b.Equity is < 0) warnings.Add("Negativ egenkapital – overvej forudbetaling.");
        }

        // Hjemmesidestatus
        var webMult = b.WebsiteStatus switch
        {
            WebsiteStatus.BrokenWebsite => 1.05m,
            WebsiteStatus.SocialOnly => 1.0m,
            WebsiteStatus.NoWebsiteFound => 1.0m,
            WebsiteStatus.WebsiteFound => 0.9m,
            _ => 1.0m
        };
        if (webMult != 1.0m) factors.Add(new($"Hjemmeside: {WebsiteLabel(b.WebsiteStatus)}", Pct(webMult)));

        var raw = basePrice * sizeMult * econMult * webMult;
        // Prisen bør ikke overstige ca. 2 % af bruttofortjenesten for helt små virksomheder
        if (gp is > 0 && raw > gp.Value * 0.02m && gp.Value < 500_000)
        {
            raw = Math.Max(_opt.MinSetupPrice, gp.Value * 0.02m);
            factors.Add(new("Loft: maks ~2 % af bruttofortjenesten", $"→ {Kr(raw)}"));
        }

        var rec = RoundTo(Math.Clamp(raw, _opt.MinSetupPrice, _opt.MaxSetupPrice), 500m);
        var low = RoundTo(Math.Max(_opt.MinSetupPrice, rec * 0.75m), 500m);
        var high = RoundTo(Math.Min(_opt.MaxSetupPrice, rec * 1.35m), 500m);

        // Månedlig pris: din standard (fx 500 kr.), lidt højere for større virksomheder
        var monthly = RoundTo(Math.Clamp(_opt.DefaultMonthlyPrice * (sizeMult >= 1.5m ? 1.5m : sizeMult >= 1.25m ? 1.2m : 1.0m), 199m, 2500m), 50m);

        var (score, reasons) = Score(b, cat, gp);
        if (b.AdProtected) warnings.Insert(0, "Reklamebeskyttet i CVR – må ikke kontaktes med uopfordret markedsføring.");
        if (b.ExcludedReason != null) warnings.Insert(0, $"Frasorteret: {b.ExcludedReason} – sandsynligvis ikke en kunde.");
        if (b.WebsiteStatus == WebsiteStatus.WebsiteFound) warnings.Add("Har allerede en hjemmeside – sælg i stedet en bedre/modernere løsning.");
        if (b.WebsiteStatus == WebsiteStatus.Uncertain) warnings.Add("Hjemmesidetjekket er usikkert – se dokumentationen og tjek selv før du ringer.");
        if (b.WebsiteStatus == WebsiteStatus.CheckFailed) warnings.Add("Hjemmesidetjekket fejlede – kør det igen før du ringer.");

        var summary = $"Foreslået pris {Kr(rec)} + {Kr(monthly)}/md. (interval {Kr(low)}–{Kr(high)}). {sizeLabel}.";
        return new PriceEstimate(low, rec, high, monthly, score, sizeLabel, summary, factors, reasons, warnings);
    }

    private static (int, List<string>) Score(Business b, CategoryDef cat, decimal? gp)
    {
        var reasons = new List<string>();
        if (b.AdProtected) return (0, new() { "Reklamebeskyttet – 0 point" });
        if (!b.IsActive) return (0, new() { "Ophørt virksomhed" });
        if (b.PipelineStatus == PipelineStatus.DoNotContact) return (0, new() { "Markeret 'Ring ikke'" });
        if (b.ExcludedReason != null) return (0, new() { $"Frasorteret: {b.ExcludedReason}" });

        var s = 0;
        switch (b.WebsiteStatus)
        {
            case WebsiteStatus.NoWebsiteFound: s += 35; reasons.Add("+35 ingen hjemmeside fundet (verificeret)"); break;
            case WebsiteStatus.SocialOnly: s += 40; reasons.Add("+40 kun sociale medier (bevidst om online synlighed)"); break;
            case WebsiteStatus.BrokenWebsite: s += 35; reasons.Add("+35 hjemmeside virker ikke / er parkeret"); break;
            case WebsiteStatus.NotChecked: s += 15; reasons.Add("+15 hjemmeside ikke tjekket endnu"); break;
            case WebsiteStatus.CheckFailed: s += 10; reasons.Add("+10 hjemmesidetjekket fejlede"); break;
            case WebsiteStatus.Uncertain: s += 8; reasons.Add("+8 usikkert om der er en hjemmeside"); break;
            case WebsiteStatus.WebsiteFound: s += 0; reasons.Add("+0 har hjemmeside"); break;
        }
        if (!string.IsNullOrWhiteSpace(b.Phone)) { s += 15; reasons.Add("+15 telefonnummer kendt"); }
        else reasons.Add("+0 intet telefonnummer");
        if (cat.ConsumerFacing) { s += 10; reasons.Add("+10 kundevendt branche (kunder søger online)"); }
        else if (cat.Key != "generic") { s += 7; reasons.Add("+7 branche hvor tilbud indhentes online"); }
        if (b.Employees is >= 2 and <= 49) { s += 10; reasons.Add("+10 2-49 ansatte"); }
        else if (b.Employees == 1) { s += 4; reasons.Add("+4 enkeltperson"); }
        if (gp is >= 500_000) { s += 10; reasons.Add("+10 bruttofortjeneste over 500.000 kr."); }
        else if (gp is > 0) { s += 4; reasons.Add("+4 positiv bruttofortjeneste"); }
        if (b.StartDate.HasValue)
        {
            var years = (DateTime.UtcNow - b.StartDate.Value).TotalDays / 365;
            if (years >= 2) { s += 5; reasons.Add("+5 etableret over 2 år"); }
            else if (years < 1) { s += 3; reasons.Add("+3 nystartet (mangler ofte website)"); }
        }
        if (!string.IsNullOrWhiteSpace(b.Street)) { s += 5; reasons.Add("+5 fysisk adresse"); }
        if (b.PipelineStatus is PipelineStatus.Lost) { s -= 30; reasons.Add("-30 har sagt nej"); }
        return (Math.Clamp(s, 0, 100), reasons);
    }

    public static string WebsiteLabel(WebsiteStatus s) => s switch
    {
        WebsiteStatus.NoWebsiteFound => "ingen hjemmeside fundet",
        WebsiteStatus.SocialOnly => "kun sociale medier",
        WebsiteStatus.Uncertain => "usikker",
        WebsiteStatus.CheckFailed => "tjek fejlede",
        WebsiteStatus.BrokenWebsite => "virker ikke",
        WebsiteStatus.WebsiteFound => "har hjemmeside",
        _ => "ikke tjekket"
    };

    private static decimal RoundTo(decimal v, decimal step) => Math.Round(v / step, MidpointRounding.AwayFromZero) * step;
    private static string Pct(decimal mult) => mult >= 1 ? $"+{(mult - 1) * 100:0} %" : $"-{(1 - mult) * 100:0} %";
    public static string Kr(decimal v) => v.ToString("#,##0", System.Globalization.CultureInfo.GetCultureInfo("da-DK")) + " kr.";
}
