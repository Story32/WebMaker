namespace WebMaker.Api.Services.Regions;

public record RegionDef(string Key, string Name, string[] Municipalities);

/// <summary>
/// Danmarks 5 regioner og 98 kommuner. Region afgøres helst ud fra kommune (præcist),
/// ellers ud fra postnummer (dækker langt de fleste – grænseområder kan afvige).
/// </summary>
public static class RegionCatalog
{
    public static readonly IReadOnlyList<RegionDef> All = new List<RegionDef>
    {
        new("Hovedstaden", "Region Hovedstaden", new[]
        {
            "København", "Frederiksberg", "Albertslund", "Ballerup", "Brøndby", "Dragør", "Gentofte", "Gladsaxe", "Glostrup",
            "Herlev", "Hvidovre", "Høje-Taastrup", "Ishøj", "Lyngby-Taarbæk", "Rødovre", "Tårnby", "Vallensbæk", "Allerød",
            "Egedal", "Fredensborg", "Frederikssund", "Furesø", "Gribskov", "Halsnæs", "Helsingør", "Hillerød", "Hørsholm",
            "Rudersdal", "Bornholm", "Christiansø"
        }),
        new("Sjælland", "Region Sjælland", new[]
        {
            "Faxe", "Greve", "Guldborgsund", "Holbæk", "Kalundborg", "Køge", "Lejre", "Lolland", "Næstved", "Odsherred",
            "Ringsted", "Roskilde", "Slagelse", "Solrød", "Sorø", "Stevns", "Vordingborg"
        }),
        new("Syddanmark", "Region Syddanmark", new[]
        {
            "Assens", "Billund", "Esbjerg", "Fanø", "Fredericia", "Faaborg-Midtfyn", "Haderslev", "Kerteminde", "Kolding",
            "Langeland", "Middelfart", "Nordfyns", "Nyborg", "Odense", "Svendborg", "Sønderborg", "Tønder", "Varde", "Vejen",
            "Vejle", "Ærø", "Aabenraa"
        }),
        new("Midtjylland", "Region Midtjylland", new[]
        {
            "Favrskov", "Hedensted", "Herning", "Holstebro", "Horsens", "Ikast-Brande", "Lemvig", "Norddjurs", "Odder",
            "Randers", "Ringkøbing-Skjern", "Samsø", "Silkeborg", "Skanderborg", "Skive", "Struer", "Syddjurs", "Viborg", "Aarhus"
        }),
        new("Nordjylland", "Region Nordjylland", new[]
        {
            "Brønderslev", "Frederikshavn", "Hjørring", "Jammerbugt", "Læsø", "Mariagerfjord", "Morsø", "Rebild", "Thisted",
            "Vesthimmerland", "Aalborg"
        }),
    };

    public static readonly string[] Keys = All.Select(r => r.Key).ToArray();

    private static readonly Dictionary<string, string> ByMunicipality = All
        .SelectMany(r => r.Municipalities.Select(m => (Key: Norm(m), Region: r.Key)))
        .ToDictionary(x => x.Key, x => x.Region);

    private static string Norm(string s)
    {
        // "LYNGBY-TAARBÆK", "Lyngby Taarbæk Kommune", "Københavns Kommune" → samme nøgle
        s = s.Trim().ToLowerInvariant();
        if (s.EndsWith(" kommune")) s = s[..^8].TrimEnd();
        if (s.StartsWith("region ")) s = s[7..];
        s = string.Join('-', s.Replace("aa", "å").Split(new[] { ' ', '-' }, StringSplitOptions.RemoveEmptyEntries));
        return s switch { "københavns" => "københavn", "nordfyn" => "nordfyns", _ => s };
    }

    public static string? FromMunicipality(string? municipality)
    {
        if (string.IsNullOrWhiteSpace(municipality)) return null;
        return ByMunicipality.TryGetValue(Norm(municipality), out var r) ? r : null;
    }

    /// <summary>Region ud fra postnummer. Tager højde for de kendte undtagelser i grænseområderne.</summary>
    public static string? FromPostalCode(string? postalCode)
    {
        if (string.IsNullOrWhiteSpace(postalCode)) return null;
        var digits = new string(postalCode.Where(char.IsDigit).ToArray());
        if (digits.Length != 4 || !int.TryParse(digits, out var p)) return null;

        return p switch
        {
            >= 2670 and <= 2690 => "Sjælland",          // Greve, Solrød, Karlslunde
            >= 1000 and <= 3799 => "Hovedstaden",       // inkl. Nordsjælland og Bornholm
            4050 => "Hovedstaden",                       // Skibby (Frederikssund)
            >= 4000 and <= 4999 => "Sjælland",
            >= 6880 and <= 6999 => "Midtjylland",       // Tarm, Skjern, Ringkøbing, Videbæk, Ulfborg …
            >= 5000 and <= 7323 => "Syddanmark",        // Fyn, Sønderjylland, Esbjerg, Kolding, Vejle, Fredericia, Billund
            >= 7700 and <= 7789 => "Nordjylland",       // Thy
            7790 => "Midtjylland",                       // Thyholm (Struer)
            >= 7900 and <= 7999 => "Nordjylland",       // Mors
            9632 => "Midtjylland",                       // Møldrup (Viborg)
            >= 7324 and <= 8999 => "Midtjylland",
            >= 9000 and <= 9999 => "Nordjylland",
            _ => null
        };
    }

    public static string? Resolve(string? municipality, string? postalCode)
        => FromMunicipality(municipality) ?? FromPostalCode(postalCode);

    /// <summary>Kommunens navn som administrativt område i OpenStreetMap, fx "Svendborg Kommune".</summary>
    public static string OsmMunicipalityArea(string municipality) => Norm(municipality) switch
    {
        "københavn" => "Københavns Kommune",
        "bornholm" => "Bornholms Regionskommune",
        _ => $"{municipality.Trim()} Kommune"
    };

    public static RegionDef? Get(string key) => All.FirstOrDefault(r => r.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
}
