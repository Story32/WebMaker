using System.Globalization;
using System.Text;

namespace WebMaker.Api.Services.Categories;

public record ServiceItem(string Name, string? Description = null, string? Price = null);

public record CategoryDef(
    string Key,
    string Label,
    string Noun,                  // "frisør", "restaurant" – used in texts
    string Icon,                  // emoji used as visual mark in generated sites
    string[] Keywords,            // words recognised in commands and free text
    string[] CvrPrefixes,         // DB07 branchekode prefixes
    string[] OsmTags,             // "key=value" pairs
    string PrimaryColor,
    string AccentColor,
    string HeroTemplate,          // {name}, {city}
    string AboutTemplate,
    ServiceItem[] Services,
    string CtaLabel,
    decimal BaseSetupPrice,
    decimal BaseMonthlyPrice,
    bool ConsumerFacing);

public static class CategoryCatalog
{
    public static readonly CategoryDef Generic = new(
        "generic", "Øvrige", "virksomhed", "✦",
        Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>(),
        "#1f2937", "#2563eb",
        "{name} – din lokale partner i {city}",
        "{name} er en lokal virksomhed i {city}. Vi lægger vægt på ordentligt håndværk, personlig service og at holde hvad vi lover. Kontakt os, så finder vi den bedste løsning sammen.",
        new[] { new ServiceItem("Rådgivning", "Vi tager en snak om dine behov og finder den rigtige løsning."), new ServiceItem("Udførelse", "Opgaven løses hurtigt, ordentligt og til aftalt pris."), new ServiceItem("Service bagefter", "Vi er her også, når opgaven er løst.") },
        "Kontakt os", 4500m, 399m, false);

    public static readonly IReadOnlyList<CategoryDef> All = new List<CategoryDef>
    {
        new("frisor", "Frisør", "frisør", "✂", new[] { "frisør", "frisor", "frisøren", "frisørsalon", "salon", "barber", "barbershop", "hair" },
            new[] { "960210", "9602" }, new[] { "shop=hairdresser" },
            "#3b2f2f", "#c08457",
            "Klip, farve og styling i {city}",
            "Hos {name} får du en frisør, der lytter. Vi tager os god tid til hver kunde, og om det er en hurtig klipning, ny farve eller styling til den store dag, går du herfra med et resultat, du er glad for.",
            new[] { new ServiceItem("Dameklip", "Inkl. vask og føn", "fra 450 kr."), new ServiceItem("Herreklip", "Klassisk eller moderne", "fra 300 kr."), new ServiceItem("Børneklip", "Under 12 år", "fra 200 kr."), new ServiceItem("Farve & striber", "Inkl. konsultation", "fra 650 kr."), new ServiceItem("Skægtrim", null, "fra 150 kr."), new ServiceItem("Bryllup & fest", "Opsætning og styling", "efter aftale") },
            "Book tid", 4500m, 399m, true),

        new("skonhed", "Skønhed & negle", "skønhedsklinik", "✿", new[] { "skønhed", "skønhedsklinik", "kosmetolog", "negle", "negleklinik", "nails", "vipper", "bryn", "spa", "massage", "wellness" },
            new[] { "960220", "960400", "9604" }, new[] { "shop=beauty", "shop=cosmetics", "shop=massage", "leisure=spa" },
            "#4a2c3a", "#d58ca3",
            "Forkælelse og skønhed i {city}",
            "{name} er dit frirum i hverdagen. Vi tilbyder behandlinger med fokus på kvalitet, hygiejne og ro – så du kan læne dig tilbage og gå herfra med et smil.",
            new[] { new ServiceItem("Ansigtsbehandling", null, "fra 495 kr."), new ServiceItem("Manicure & gelé", null, "fra 350 kr."), new ServiceItem("Vipper & bryn", null, "fra 250 kr."), new ServiceItem("Massage", "30 / 60 min.", "fra 395 kr.") },
            "Book behandling", 4500m, 399m, true),

        new("restaurant", "Restaurant", "restaurant", "🍽", new[] { "restaurant", "restauranten", "spisested", "pizzeria", "pizza", "grill", "grillbar", "sushi", "burger", "kebab", "thai", "takeaway", "bistro" },
            new[] { "561010", "561020", "5610", "5621", "5629" }, new[] { "amenity=restaurant", "amenity=fast_food" },
            "#2b1d16", "#e07a3f",
            "God mad i hjertet af {city}",
            "Hos {name} laver vi mad fra bunden med gode råvarer. Kig forbi til en hyggelig aften, eller bestil takeaway og nyd det derhjemme.",
            new[] { new ServiceItem("Frokost", "Hver dag"), new ServiceItem("Aftenmenu", "Hele kortet"), new ServiceItem("Takeaway", "Ring og bestil – klar til afhentning"), new ServiceItem("Selskaber", "Vi laver menuer til fester og firmaarrangementer") },
            "Bestil bord", 5500m, 449m, true),

        new("cafe", "Café & bar", "café", "☕", new[] { "café", "cafe", "kaffebar", "bar", "værtshus", "pub", "vinbar", "ishus", "is" },
            new[] { "563000", "5630" }, new[] { "amenity=cafe", "amenity=bar", "amenity=pub", "amenity=ice_cream" },
            "#2f2a24", "#b7824d",
            "Hyggelige stunder i {city}",
            "{name} er stedet, hvor man mødes. God kaffe, lækre sager og en stemning, der får dig til at blive lidt længere.",
            new[] { new ServiceItem("Kaffe & te"), new ServiceItem("Brunch", "Weekend"), new ServiceItem("Kage & sødt"), new ServiceItem("Arrangementer", "Lej lokalet til din begivenhed") },
            "Find os", 4500m, 399m, true),

        new("bager", "Bager", "bager", "🥐", new[] { "bager", "bageri", "bageren", "konditori", "kagebutik" },
            new[] { "107120", "1071", "472400", "4724" }, new[] { "shop=bakery", "shop=pastry", "shop=confectionery" },
            "#3a2a1a", "#d9a441",
            "Friskbagt hver morgen i {city}",
            "Hos {name} tænder vi ovnene, mens byen sover. Brød, kager og morgenbrød bagt med tid og gode råvarer – hver eneste dag.",
            new[] { new ServiceItem("Morgenbrød"), new ServiceItem("Surdejsbrød"), new ServiceItem("Kager & lagkager", "Bestil til fødselsdag og fest"), new ServiceItem("Sandwich & frokost") },
            "Bestil kage", 4500m, 399m, true),

        new("elektriker", "Elektriker", "elektriker", "⚡", new[] { "elektriker", "elektrikeren", "el-installatør", "elinstallatør", "el" },
            new[] { "432100", "4321" }, new[] { "craft=electrician" },
            "#0f2235", "#f2b705",
            "Elektriker i {city} og omegn",
            "{name} løser alle typer el-opgaver for private og erhverv – fra en ny stikkontakt til komplette installationer. Vi kommer til tiden, rydder op efter os og giver fast pris, når det er muligt.",
            new[] { new ServiceItem("El-installationer", "Nybyg og renovering"), new ServiceItem("Fejlfinding", "Hurtig udrykning"), new ServiceItem("Ladestandere", "Til elbil"), new ServiceItem("Belysning", "Inde og ude"), new ServiceItem("Tavler & HPFI-relæer") },
            "Få et tilbud", 6000m, 449m, false),

        new("vvs", "VVS", "VVS-installatør", "🔧", new[] { "vvs", "vvs'er", "blikkenslager", "vvs-installatør", "kloak" },
            new[] { "432200", "4322" }, new[] { "craft=plumber", "craft=hvac" },
            "#0e2a3b", "#1fa2d6",
            "VVS-hjælp i {city} – hurtigt og ordentligt",
            "{name} hjælper med alt fra dryppende vandhaner til nye badeværelser og varmepumper. Erfarne folk, klare aftaler og ordentlig rengøring efter os.",
            new[] { new ServiceItem("Badeværelser"), new ServiceItem("Varme & varmepumper"), new ServiceItem("Akut VVS", "Udrykning"), new ServiceItem("Service & eftersyn") },
            "Få et tilbud", 6000m, 449m, false),

        new("tomrer", "Tømrer & snedker", "tømrer", "🪚", new[] { "tømrer", "tømreren", "tomrer", "snedker", "snedkeren", "byggefirma", "entreprenør" },
            new[] { "433200", "4332", "412000", "4120", "1623" }, new[] { "craft=carpenter", "craft=joiner" },
            "#2d2418", "#c7772e",
            "Tømrer i {city} – fra små reparationer til store projekter",
            "{name} står for solidt håndværk. Vi bygger, renoverer og reparerer med respekt for dit hjem, og du får en fast kontaktperson fra start til slut.",
            new[] { new ServiceItem("Tag & vinduer"), new ServiceItem("Tilbygning & renovering"), new ServiceItem("Terrasser & carporte"), new ServiceItem("Køkkenmontering"), new ServiceItem("Gulve") },
            "Få et tilbud", 6000m, 449m, false),

        new("maler", "Maler", "maler", "🖌", new[] { "maler", "maleren", "malerfirma", "malermester" },
            new[] { "433410", "4334" }, new[] { "craft=painter" },
            "#1d2733", "#4f8bd6",
            "Malerarbejde i {city} med flot finish",
            "{name} sørger for skarpe kanter og et resultat, der holder. Vi afdækker grundigt, overholder aftaler og efterlader dit hjem rent.",
            new[] { new ServiceItem("Indvendig maling"), new ServiceItem("Udvendig maling"), new ServiceItem("Tapetsering"), new ServiceItem("Erhverv & boligforeninger") },
            "Få et tilbud", 5500m, 399m, false),

        new("murer", "Murer", "murer", "🧱", new[] { "murer", "mureren", "murermester", "flisemurer", "brolægger" },
            new[] { "439910", "4399", "4331", "433100" }, new[] { "craft=bricklayer", "craft=stonemason", "craft=tiler" },
            "#2e2522", "#b5532f",
            "Murer i {city} – solidt arbejde, der holder",
            "{name} udfører murerarbejde for private og erhverv. Fra badeværelser og klinker til facader og nybyg.",
            new[] { new ServiceItem("Badeværelser & fliser"), new ServiceItem("Facaderenovering"), new ServiceItem("Nybyg & tilbygning"), new ServiceItem("Reparationer") },
            "Få et tilbud", 6000m, 449m, false),

        new("tag", "Tagdækker", "tagdækker", "🏠", new[] { "tagdækker", "tag", "tagfirma", "tækkemand" },
            new[] { "439100", "4391" }, new[] { "craft=roofer" },
            "#1f2a30", "#d0662e",
            "Nyt tag eller reparation i {city}",
            "{name} lægger og reparerer tage af alle typer. Gratis besigtigelse og klart tilbud.",
            new[] { new ServiceItem("Nyt tag"), new ServiceItem("Tagreparation"), new ServiceItem("Tagrender"), new ServiceItem("Ovenlysvinduer") },
            "Gratis besigtigelse", 6000m, 449m, false),

        new("gartner", "Anlægsgartner", "anlægsgartner", "🌿", new[] { "gartner", "anlægsgartner", "havemand", "haveservice", "brolægning" },
            new[] { "813000", "8130" }, new[] { "craft=gardener", "shop=garden_centre" },
            "#1d3022", "#5aa25a",
            "Smukke haver i {city} og omegn",
            "{name} anlægger og vedligeholder haver for private og erhverv. Vi skaber udearealer, der er til at leve i.",
            new[] { new ServiceItem("Havedesign & anlæg"), new ServiceItem("Belægning"), new ServiceItem("Hækklipning & beskæring"), new ServiceItem("Fast vedligeholdelse") },
            "Få et tilbud", 5500m, 399m, false),

        new("auto", "Autoværksted", "autoværksted", "🚗", new[] { "værksted", "autoværksted", "mekaniker", "bilværksted", "autolakering", "dækcenter", "bilforhandler" },
            new[] { "452010", "4520", "451100", "4511", "4532" }, new[] { "shop=car_repair", "shop=tyres", "shop=car" },
            "#1a1f26", "#d43f3a",
            "Dit lokale værksted i {city}",
            "{name} servicerer og reparerer alle bilmærker. Ærlig snak, faste priser og bilen klar, når vi har lovet det.",
            new[] { new ServiceItem("Service & eftersyn", "Alle mærker"), new ServiceItem("Reparationer"), new ServiceItem("Dækskift & opbevaring"), new ServiceItem("Klargøring til syn"), new ServiceItem("Aircondition") },
            "Book tid", 5500m, 449m, true),

        new("rengoring", "Rengøring", "rengøringsfirma", "✨", new[] { "rengøring", "rengøringsfirma", "rengoring", "vinduespudser", "vinduespudsning" },
            new[] { "812100", "812200", "8121", "8122", "8129" }, new[] { "shop=dry_cleaning", "craft=cleaning" },
            "#13293d", "#3fb6a8",
            "Rengøring i {city}, du kan stole på",
            "{name} leverer grundig og fleksibel rengøring til private og erhverv. Faste teams, faste aftaler – og et resultat, du kan se.",
            new[] { new ServiceItem("Privat rengøring"), new ServiceItem("Erhvervsrengøring"), new ServiceItem("Flytterengøring"), new ServiceItem("Vinduespudsning") },
            "Få et tilbud", 5000m, 399m, false),

        new("fitness", "Fitness & træning", "træningscenter", "💪", new[] { "fitness", "træning", "personlig træner", "pt", "yoga", "pilates", "crossfit", "kampsport" },
            new[] { "931300", "9313", "931100", "9311", "855100", "8551" }, new[] { "leisure=fitness_centre", "leisure=sports_centre" },
            "#14151a", "#e94f37",
            "Træning der virker – i {city}",
            "Hos {name} får du træning med personlig vejledning, et stærkt fællesskab og resultater, du kan mærke.",
            new[] { new ServiceItem("Medlemskab"), new ServiceItem("Personlig træning"), new ServiceItem("Holdtræning"), new ServiceItem("Introforløb") },
            "Prøv gratis", 5500m, 449m, true),

        new("klinik", "Klinik & sundhed", "klinik", "✚", new[] { "tandlæge", "fysioterapeut", "fysioterapi", "kiropraktor", "klinik", "zoneterapeut", "psykolog", "læge", "fodterapeut", "akupunktur" },
            new[] { "862300", "8623", "869010", "869020", "8690", "862200" }, new[] { "amenity=dentist", "healthcare=physiotherapist", "healthcare=dentist", "amenity=clinic", "healthcare=alternative", "healthcare=podiatrist", "healthcare=psychotherapist" },
            "#123040", "#2a9d8f",
            "Professionel behandling i {city}",
            "{name} tilbyder faglig og tryg behandling med tid til dig. Vi tager udgangspunkt i dine behov og lægger en plan sammen med dig.",
            new[] { new ServiceItem("Første konsultation"), new ServiceItem("Behandling"), new ServiceItem("Opfølgning"), new ServiceItem("Forebyggelse") },
            "Book tid", 6500m, 449m, true),

        new("dyr", "Dyr", "dyreklinik", "🐾", new[] { "dyrlæge", "dyreklinik", "hundefrisør", "dyrehandel", "hundepension" },
            new[] { "750000", "7500" }, new[] { "amenity=veterinary", "shop=pet", "shop=pet_grooming" },
            "#22313f", "#e5a823",
            "Omsorg for dit dyr i {city}",
            "{name} giver dit dyr den bedste pleje med faglighed og omsorg.",
            new[] { new ServiceItem("Konsultation"), new ServiceItem("Vaccination"), new ServiceItem("Pleje & trimning"), new ServiceItem("Rådgivning") },
            "Book tid", 5500m, 399m, true),

        new("butik", "Butik", "butik", "🛍", new[] { "butik", "forretning", "blomster", "blomsterbutik", "tøjbutik", "boutique", "købmand", "slagter", "fiskehandler", "isenkræmmer", "cykelhandler", "cykel", "optiker", "guldsmed" },
            new[] { "47" }, new[] { "shop=florist", "shop=clothes", "shop=butcher", "shop=seafood", "shop=bicycle", "shop=optician", "shop=jewelry", "shop=gift", "shop=hardware", "shop=convenience", "shop=shoes", "shop=furniture", "shop=interior_decoration" },
            "#24252a", "#8a5cf6",
            "Din lokale butik i {city}",
            "{name} er en lokal butik med personlig betjening og et nøje udvalgt sortiment. Kig forbi – vi hjælper gerne.",
            new[] { new ServiceItem("Sortiment", "Nøje udvalgte varer"), new ServiceItem("Personlig rådgivning"), new ServiceItem("Bestilling", "Vi skaffer det, du mangler"), new ServiceItem("Gavekort") },
            "Find vej", 5000m, 399m, true),

        new("radgivning", "Rådgivning", "rådgivningsvirksomhed", "◆", new[] { "revisor", "bogholder", "bogføring", "advokat", "rådgiver", "konsulent", "ejendomsmægler", "forsikring" },
            new[] { "6910", "6920", "7022", "6831" }, new[] { "office=accountant", "office=lawyer", "office=estate_agent", "office=consulting", "office=tax_advisor" },
            "#14213d", "#3a7bd5",
            "Professionel rådgivning i {city}",
            "{name} hjælper virksomheder og private med kompetent og personlig rådgivning. Vi taler et sprog, du forstår.",
            new[] { new ServiceItem("Indledende møde", "Uforpligtende"), new ServiceItem("Løbende rådgivning"), new ServiceItem("Projekter"), new ServiceItem("Faste aftaler") },
            "Book et møde", 7000m, 499m, false),
    };

    private static readonly Dictionary<string, CategoryDef> ByKey = All.Concat(new[] { Generic }).ToDictionary(c => c.Key);

    public static CategoryDef Get(string? key) => key != null && ByKey.TryGetValue(key, out var c) ? c : Generic;

    public static CategoryDef FromIndustryCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return Generic;
        code = code.Trim();
        // longest prefix wins
        CategoryDef? best = null; var bestLen = 0;
        foreach (var c in All)
            foreach (var p in c.CvrPrefixes)
                if (code.StartsWith(p, StringComparison.Ordinal) && p.Length > bestLen) { best = c; bestLen = p.Length; }
        return best ?? Generic;
    }

    public static CategoryDef FromOsmTags(IReadOnlyDictionary<string, string> tags)
    {
        foreach (var c in All)
            foreach (var t in c.OsmTags)
            {
                var i = t.IndexOf('=');
                if (tags.TryGetValue(t[..i], out var v) && v == t[(i + 1)..]) return c;
            }
        if (tags.ContainsKey("shop")) return Get("butik");
        if (tags.ContainsKey("craft")) return Get("tomrer");
        return Generic;
    }

    public static CategoryDef FromText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Generic;
        var t = " " + Normalize(text) + " ";
        foreach (var c in All)
            foreach (var k in c.Keywords)
            {
                var nk = Normalize(k);
                if (t.Contains(" " + nk + " ") || (nk.Length >= 5 && t.Contains(nk))) return c;
            }
        return Generic;
    }

    /// <summary>Find a category keyword as a whole word inside text. Returns category and the matched word.</summary>
    public static (CategoryDef? Category, string? Word) FindKeyword(string text)
    {
        var words = Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var w in words)
            foreach (var c in All)
                if (c.Keywords.Any(k => Normalize(k) == w)) return (c, w);
        return (null, null);
    }

    public static string Normalize(string s)
    {
        s = s.ToLowerInvariant().Trim();
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
            sb.Append(char.IsLetterOrDigit(ch) || ch == 'æ' || ch == 'ø' || ch == 'å' ? ch : ' ');
        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>ASCII slug: "Frisør Carl ApS" -> "frisoer-carl".</summary>
    public static string Slugify(string s, int maxLen = 60)
    {
        s = s.ToLowerInvariant()
            .Replace("æ", "ae").Replace("ø", "oe").Replace("å", "aa").Replace("ü", "u").Replace("é", "e").Replace("&", " og ");
        s = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var ch in s)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(ch is >= 'a' and <= 'z' or >= '0' and <= '9' ? ch : '-');
        }
        var slug = string.Join('-', sb.ToString().Split('-', StringSplitOptions.RemoveEmptyEntries));
        foreach (var suffix in new[] { "-aps", "-a-s", "-as", "-ivs", "-i-s", "-is", "-p-s", "-k-s", "-v" })
            if (slug.EndsWith(suffix)) slug = slug[..^suffix.Length];
        if (slug.Length > maxLen) slug = slug[..maxLen].TrimEnd('-');
        return slug.Length == 0 ? "side" : slug;
    }

    /// <summary>Removes legal suffixes for display: "Frisør Carl ApS" -> "Frisør Carl".</summary>
    public static string DisplayName(string name)
    {
        var n = name.Trim();
        foreach (var suffix in new[] { " ApS", " A/S", " IVS", " I/S", " P/S", " K/S", " v/", " Aps", " APS" })
        {
            var i = n.IndexOf(suffix, StringComparison.Ordinal);
            if (i > 2 && (i + suffix.Length == n.Length || suffix == " v/")) n = n[..i];
        }
        return n.Trim().TrimEnd(',', '-').Trim();
    }
}
