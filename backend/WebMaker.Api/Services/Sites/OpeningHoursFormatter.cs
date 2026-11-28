using System.Text.RegularExpressions;

namespace WebMaker.Api.Services.Sites;

/// <summary>Oversætter OpenStreetMap-åbningstider ("Mo-Fr 09:00-17:30; Sa 09:00-13:00") til dansk tekst.</summary>
public static class OpeningHoursFormatter
{
    private static readonly Dictionary<string, string> Days = new()
    {
        ["Mo"] = "Mandag", ["Tu"] = "Tirsdag", ["We"] = "Onsdag", ["Th"] = "Torsdag",
        ["Fr"] = "Fredag", ["Sa"] = "Lørdag", ["Su"] = "Søndag", ["PH"] = "Helligdage"
    };

    public static List<string> Format(string? osm)
    {
        if (string.IsNullOrWhiteSpace(osm)) return new();
        if (osm.Trim() == "24/7") return new() { "Alle dage: døgnåbent" };
        var lines = new List<string>();
        foreach (var rule in osm.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var m = Regex.Match(rule, @"^(?<days>[A-Za-z,\- ]+?)\s+(?<times>.+)$");
            if (!m.Success) { lines.Add(rule); continue; }
            var days = TranslateDays(m.Groups["days"].Value.Trim());
            var times = m.Groups["times"].Value.Trim();
            times = times.Equals("off", StringComparison.OrdinalIgnoreCase) || times.Equals("closed", StringComparison.OrdinalIgnoreCase)
                ? "Lukket"
                : times.Replace("-", "–").Replace(",", ", ");
            lines.Add($"{days}: {times}");
        }
        return lines;
    }

    private static string TranslateDays(string spec)
    {
        var parts = spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(p =>
        {
            var range = p.Split('-');
            string T(string d) => Days.TryGetValue(d.Trim(), out var n) ? n : d;
            return range.Length == 2 ? $"{T(range[0])}–{T(range[1]).ToLowerInvariant()}" : T(range[0]);
        });
        return string.Join(", ", parts);
    }

    public static List<string> DefaultFor(string category) => category switch
    {
        "restaurant" => new() { "Mandag–torsdag: 16:00–21:30", "Fredag–lørdag: 16:00–22:30", "Søndag: 16:00–21:00" },
        "cafe" => new() { "Mandag–fredag: 08:00–18:00", "Lørdag–søndag: 09:00–17:00" },
        "bager" => new() { "Mandag–fredag: 06:30–17:30", "Lørdag–søndag: 06:30–15:00" },
        "frisor" or "skonhed" => new() { "Mandag: Lukket", "Tirsdag–fredag: 09:00–17:30", "Lørdag: 09:00–13:00" },
        "butik" => new() { "Mandag–fredag: 10:00–17:30", "Lørdag: 10:00–14:00" },
        "fitness" => new() { "Alle dage: 05:00–23:00" },
        "auto" => new() { "Mandag–torsdag: 07:30–16:00", "Fredag: 07:30–14:00" },
        _ => new() { "Mandag–fredag: 08:00–16:00" }
    };
}
