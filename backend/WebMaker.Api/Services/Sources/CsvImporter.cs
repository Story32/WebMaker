using System.Globalization;
using System.Text;
using WebMaker.Api.Services.Categories;

namespace WebMaker.Api.Services.Sources;

/// <summary>
/// Importer virksomheder fra CSV (fx eksport fra Overture Maps, Excel eller en købt liste).
/// Kolonnenavne genkendes på dansk og engelsk. Separator (; eller ,) findes automatisk.
/// </summary>
public static class CsvImporter
{
    private static readonly Dictionary<string, string[]> Aliases = new()
    {
        ["name"] = new[] { "name", "navn", "firmanavn", "virksomhed", "company", "names.primary" },
        ["cvr"] = new[] { "cvr", "cvrnummer", "cvr_nummer", "vat" },
        ["phone"] = new[] { "phone", "telefon", "tlf", "phones", "telefonnummer" },
        ["email"] = new[] { "email", "e-mail", "mail", "emails" },
        ["website"] = new[] { "website", "hjemmeside", "web", "url", "websites" },
        ["street"] = new[] { "street", "adresse", "address", "vej", "freeform" },
        ["postal"] = new[] { "postalcode", "postnr", "postnummer", "zip", "zipcode", "postcode" },
        ["city"] = new[] { "city", "by", "postdistrikt", "locality" },
        ["category"] = new[] { "category", "kategori", "categories.primary", "type" },
        ["industrycode"] = new[] { "industrycode", "branchekode", "branche_kode" },
        ["industrytext"] = new[] { "industry", "branche", "branchetekst" },
        ["lat"] = new[] { "lat", "latitude" },
        ["lon"] = new[] { "lon", "lng", "longitude" },
        ["facebook"] = new[] { "facebook", "facebookurl", "socials" },
        ["openinghours"] = new[] { "openinghours", "opening_hours", "åbningstider" },
        ["employees"] = new[] { "employees", "ansatte", "antalansatte" },
    };

    public static List<RawBusiness> Parse(string text)
    {
        var lines = SplitRecords(text);
        if (lines.Count < 2) return new();
        var delim = lines[0].Count(c => c == ';') > lines[0].Count(c => c == ',') ? ';' : (lines[0].Contains('\t') ? '\t' : ',');
        var header = ParseLine(lines[0], delim).Select(h => h.Trim().Trim('﻿').ToLowerInvariant().Replace(" ", "")).ToList();
        var idx = new Dictionary<string, int>();
        foreach (var (key, names) in Aliases)
        {
            var i = header.FindIndex(h => names.Contains(h));
            if (i >= 0) idx[key] = i;
        }
        if (!idx.ContainsKey("name")) throw new FormatException("CSV skal have en kolonne 'name' eller 'navn'.");

        var result = new List<RawBusiness>();
        for (var li = 1; li < lines.Count; li++)
        {
            var cols = ParseLine(lines[li], delim);
            string? Get(string key) => idx.TryGetValue(key, out var i) && i < cols.Count && !string.IsNullOrWhiteSpace(cols[i]) ? cols[i].Trim() : null;
            var name = Get("name");
            if (name == null) continue;

            var website = Get("website");
            var fb = Get("facebook");
            if (website != null && ContactNormalizer.IsSocial(website)) { fb ??= website; }
            var code = Get("industrycode");
            var cat = Get("category");
            var category = code != null ? CategoryCatalog.FromIndustryCode(code)
                : cat != null ? (CategoryCatalog.All.FirstOrDefault(c => c.Key == cat) ?? FromOverture(cat) ?? CategoryCatalog.FromText(cat))
                : CategoryCatalog.FromText(name);

            result.Add(new RawBusiness
            {
                Source = "csv",
                SourceId = Get("cvr") ?? $"{name}|{Get("postal")}",
                Name = name,
                Cvr = Get("cvr") is { } c ? new string(c.Where(char.IsDigit).ToArray()) : null,
                Phone = ContactNormalizer.Phone(Get("phone")),
                Email = Get("email"),
                Website = website != null && !ContactNormalizer.IsSocial(website) ? ContactNormalizer.Url(website) : null,
                FacebookUrl = fb != null ? ContactNormalizer.Url(fb) : null,
                Street = Get("street"),
                PostalCode = Get("postal"),
                City = Get("city"),
                IndustryCode = code,
                IndustryText = Get("industrytext") ?? cat,
                Category = category.Key,
                Latitude = double.TryParse(Get("lat"), NumberStyles.Float, CultureInfo.InvariantCulture, out var la) ? la : null,
                Longitude = double.TryParse(Get("lon"), NumberStyles.Float, CultureInfo.InvariantCulture, out var lo) ? lo : null,
                OpeningHours = Get("openinghours"),
                Employees = int.TryParse(Get("employees"), out var emp) ? emp : null,
            });
        }
        return result;
    }

    /// <summary>Overture Maps / Google-lignende kategorier (engelsk) til vores nøgler.</summary>
    private static readonly (string Contains, string Key)[] OvertureMap =
    {
        ("restaurant", "restaurant"), ("hair", "frisor"), ("barber", "frisor"), ("beauty", "skonhed"), ("nail", "skonhed"), ("massage", "skonhed"), ("cosmetic", "skonhed"),
        ("pizza", "restaurant"), ("restaurant", "restaurant"), ("fast_food", "restaurant"), ("burger", "restaurant"), ("sushi", "restaurant"),
        ("cafe", "cafe"), ("coffee", "cafe"), ("bar", "cafe"), ("pub", "cafe"), ("ice_cream", "cafe"),
        ("bakery", "bager"), ("pastry", "bager"), ("electrician", "elektriker"), ("plumb", "vvs"), ("hvac", "vvs"),
        ("carpent", "tomrer"), ("construction", "tomrer"), ("contractor", "tomrer"), ("painter", "maler"), ("painting", "maler"),
        ("mason", "murer"), ("tile", "murer"), ("roof", "tag"), ("landscap", "gartner"), ("garden", "gartner"),
        ("auto", "auto"), ("car_", "auto"), ("tire", "auto"), ("mechanic", "auto"), ("clean", "rengoring"),
        ("gym", "fitness"), ("fitness", "fitness"), ("yoga", "fitness"), ("pilates", "fitness"), ("martial", "fitness"),
        ("dentist", "klinik"), ("physio", "klinik"), ("chiropract", "klinik"), ("clinic", "klinik"), ("doctor", "klinik"), ("psycholog", "klinik"),
        ("veterin", "dyr"), ("pet_", "dyr"), ("spa", "skonhed"), ("account", "radgivning"), ("lawyer", "radgivning"), ("legal", "radgivning"), ("real_estate", "radgivning"),
        ("store", "butik"), ("shop", "butik"), ("florist", "butik"), ("boutique", "butik"), ("retail", "butik"), ("butcher", "butik"),
    };

    private static CategoryDef? FromOverture(string cat)
    {
        var c = cat.ToLowerInvariant();
        foreach (var (contains, key) in OvertureMap)
            if (c.Contains(contains)) return CategoryCatalog.Get(key);
        return null;
    }

    private static List<string> SplitRecords(string text)
    {
        // Split on newlines that are not inside quotes
        var records = new List<string>();
        var sb = new StringBuilder();
        var inQ = false;
        foreach (var ch in text)
        {
            if (ch == '"') inQ = !inQ;
            if ((ch == '\n') && !inQ) { if (sb.ToString().Trim().Length > 0) records.Add(sb.ToString().TrimEnd('\r')); sb.Clear(); continue; }
            sb.Append(ch);
        }
        if (sb.ToString().Trim().Length > 0) records.Add(sb.ToString().TrimEnd('\r'));
        return records;
    }

    public static List<string> ParseLine(string line, char delim)
    {
        var cols = new List<string>();
        var sb = new StringBuilder();
        var inQ = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (inQ)
            {
                if (ch == '"' && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                else if (ch == '"') inQ = false;
                else sb.Append(ch);
            }
            else if (ch == '"') inQ = true;
            else if (ch == delim) { cols.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(ch);
        }
        cols.Add(sb.ToString());
        return cols;
    }
}
