using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using WebMaker.Api.Data;

namespace WebMaker.Api.Services.WebsiteCheck;

/// <summary>
/// Frasorterer organisationer, der ikke er kunder: andelsboligforeninger, ejerforeninger, grundejerforeninger,
/// offentlige myndigheder m.fl. Reglerne er konfigurerbare (WebMaker:Verification:Exclusion) – standardreglerne herunder
/// bruges, når en liste ikke er sat.
/// </summary>
public class LeadExclusion
{
    public static readonly IReadOnlyList<ExclusionRule> DefaultNameRules = new[]
    {
        new ExclusionRule(@"(^|[^\p{L}\d])(a\s*[/.]\s*b|abf)([^\p{L}\d]|$)", "Andelsboligforening (A/B)"),
        new ExclusionRule(@"andels\s*bolig", "Andelsboligforening"),
        new ExclusionRule(@"(^|[^\p{L}\d])e\s*[/.]\s*f([^\p{L}\d]|$)", "Ejerforening (E/F)"),
        new ExclusionRule(@"ejerforening", "Ejerforening"),
        new ExclusionRule(@"(^|[^\p{L}\d])g\s*[/.]\s*f([^\p{L}\d]|$)|grundejerforening", "Grundejerforening"),
        new ExclusionRule(@"(^|[^\p{L}\d])h\s*[/.]\s*f([^\p{L}\d]|$)|haveforening|kolonihave", "Haveforening"),
        new ExclusionRule(@"boligforening|boligselskab|beboerforening|almen\s*bolig", "Boligforening/-selskab"),
        new ExclusionRule(@"antenneforening|vejlaug|vandværk|varmeværk|fjernvarme", "Forsyning/forening"),
        new ExclusionRule(@"(^|[^\p{L}])(kommune|regionskommune|region\s+(hovedstaden|sjælland|syddanmark|midtjylland|nordjylland))([^\p{L}]|$)", "Offentlig myndighed"),
        new ExclusionRule(@"(^|[^\p{L}])(sogn|menighedsråd|kirkegård)([^\p{L}]|$)", "Kirkelig institution"),
    };

    /// <summary>DB07-branchekoder (6 cifre uden punktum; et præfiks dækker underkoder).</summary>
    public static readonly IReadOnlyList<ExclusionRule> DefaultIndustryCodes = new[]
    {
        new ExclusionRule("682020", "Branche: udlejning af private andelsboliger"),
        new ExclusionRule("682030", "Branche: udlejning af almene boliger"),
        new ExclusionRule("8411", "Branche: offentlig administration"),
        new ExclusionRule("8412", "Branche: offentlig administration"),
        new ExclusionRule("8413", "Branche: offentlig administration"),
        new ExclusionRule("842", "Branche: offentlig administration"),
        new ExclusionRule("941", "Branche: erhvervs-/arbejdsgiverorganisation"),
        new ExclusionRule("942", "Branche: fagforening"),
        new ExclusionRule("9491", "Branche: religiøs organisation"),
        new ExclusionRule("9492", "Branche: politisk parti"),
        new ExclusionRule("99", "Branche: ekstraterritoriale organisationer"),
    };

    public static readonly IReadOnlyList<ExclusionRule> DefaultIndustryTexts = new[]
    {
        new ExclusionRule(@"andelsbolig|ejerforening|grundejerforening|almene boliger", "Branche: boligforening"),
        new ExclusionRule(@"offentlig administration|forsvar|politi", "Branche: offentlig myndighed"),
    };

    public static readonly IReadOnlyList<ExclusionRule> DefaultCompanyForms = new[]
    {
        new ExclusionRule(@"^(kommune|region|statslig|offentlig|folkekirke)", "Selskabsform: offentlig/kirkelig"),
    };

    private readonly bool _enabled;
    private readonly List<(Regex Rx, string Reason)> _names;
    private readonly List<(string Prefix, string Reason)> _codes;
    private readonly List<(Regex Rx, string Reason)> _texts;
    private readonly List<(Regex Rx, string Reason)> _forms;

    public LeadExclusion(IOptions<WebMakerOptions> opt) : this(opt.Value.Verification.Exclusion) { }

    public LeadExclusion(ExclusionOptions o)
    {
        _enabled = o.Enabled;
        _names = Compile(o.NameRules ?? DefaultNameRules);
        _codes = (o.IndustryCodes ?? DefaultIndustryCodes).Where(r => !string.IsNullOrWhiteSpace(r.Pattern))
            .Select(r => (Digits(r.Pattern), r.Reason)).ToList();
        _texts = Compile(o.IndustryTexts ?? DefaultIndustryTexts);
        _forms = Compile(o.CompanyForms ?? DefaultCompanyForms);
    }

    private static List<(Regex, string)> Compile(IEnumerable<ExclusionRule> rules)
        => rules.Where(r => !string.IsNullOrWhiteSpace(r.Pattern))
            .Select(r => (new Regex(r.Pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200)), r.Reason))
            .ToList();

    private static string Digits(string s) => new(s.Where(char.IsDigit).ToArray());

    /// <summary>Returnerer begrundelsen hvis virksomheden skal frasorteres, ellers null.</summary>
    public string? Evaluate(string name, string? industryCode, string? industryText, string? companyForm)
    {
        if (!_enabled) return null;
        foreach (var (rx, reason) in _names) if (rx.IsMatch(name ?? "")) return reason;
        var code = Digits(industryCode ?? "");
        if (code.Length > 0) foreach (var (prefix, reason) in _codes) if (prefix.Length > 0 && code.StartsWith(prefix)) return reason;
        if (!string.IsNullOrWhiteSpace(industryText)) foreach (var (rx, reason) in _texts) if (rx.IsMatch(industryText)) return reason;
        if (!string.IsNullOrWhiteSpace(companyForm)) foreach (var (rx, reason) in _forms) if (rx.IsMatch(companyForm)) return reason;
        return null;
    }

    public string? Evaluate(Business b) => b.ManualInclude ? null : Evaluate(b.Name, b.IndustryCode, b.IndustryText, b.CompanyForm);
}
