using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace WebMaker.Api.Services.WebsiteCheck;

/// <summary>
/// Normalisering af danske virksomhedsnavne: specialtegn (æ/ø/å, é, ü …), forkortelser (A/B, E/F, Skt.),
/// selskabsformer (ApS, A/S, IVS …), stavevarianter (aa/å, oe/ø) og små stavefejl.
/// </summary>
public static partial class NameNormalizer
{
    /// <summary>Forkortelser der udvides før sammenligning. Nøglen matches som helt ord (uden forskel på store/små bogstaver).</summary>
    private static readonly (Regex Pattern, string Replacement)[] Abbreviations =
    {
        (new Regex(@"(?<![\p{L}\d])a\s*[/.]\s*b\.?(?![\p{L}\d])", RegexOptions.IgnoreCase), " andelsboligforeningen "),
        (new Regex(@"(?<![\p{L}\d])abf(?![\p{L}\d])", RegexOptions.IgnoreCase), " andelsboligforeningen "),
        (new Regex(@"(?<![\p{L}\d])e\s*[/.]\s*f\.?(?![\p{L}\d])", RegexOptions.IgnoreCase), " ejerforeningen "),
        (new Regex(@"(?<![\p{L}\d])g\s*[/.]\s*f\.?(?![\p{L}\d])", RegexOptions.IgnoreCase), " grundejerforeningen "),
        (new Regex(@"(?<![\p{L}\d])h\s*[/.]\s*f\.?(?![\p{L}\d])", RegexOptions.IgnoreCase), " haveforeningen "),
        // Kun Skt./Sct. – "St." kan også betyde "Store" (St. Kongensgade)
        (new Regex(@"(?<![\p{L}\d])(skt|sct)\.?(?![\p{L}\d])", RegexOptions.IgnoreCase), " sankt "),
        (new Regex(@"(?<![\p{L}\d])kbh\.?(?![\p{L}\d])", RegexOptions.IgnoreCase), " københavn "),
        (new Regex(@"\s*&\s*"), " og "),
        (new Regex(@"\s\+\s"), " og "),
    };

    /// <summary>Selskabsformer: fjernes helt (de siger intet om hvem virksomheden er).</summary>
    private static readonly Regex LegalForms = new(
        @"(?<![\p{L}\d])(aps|a\s*/\s*s|a\.s\.|ivs|i\s*/\s*s|k\s*/\s*s|p\s*/\s*s|s\.m\.b\.a\.?|smba|a\.m\.b\.a\.?|amba|f\.m\.b\.a\.?|fmba|enkeltmandsvirksomhed|interessentskab|anpartsselskab|aktieselskab)(?![\p{L}\d])",
        RegexOptions.IgnoreCase);

    /// <summary>"v/ Ejer Navn" og "c/o ..." – alt efter er ejer/administrator, ikke virksomhedens navn.</summary>
    private static readonly Regex OwnerSuffix = new(@"(?<![\p{L}\d])(v\s*/|c\s*/\s*o|ved\s+indehaver)\s.*$", RegexOptions.IgnoreCase);

    /// <summary>Ord der ikke kendetegner en bestemt virksomhed (tælles ikke som navnematch).</summary>
    public static readonly HashSet<string> WeakWords = new(StringComparer.Ordinal)
    {
        "og", "the", "and", "af", "i", "ved", "til", "for", "de", "den", "det", "en", "et", "paa", "pa", "hos", "co", "company", "firma",
        "service", "services", "danmark", "denmark", "dk", "holding", "gruppen", "group", "aps", "as",
        "andelsboligforeningen", "andelsboligforening", "ejerforeningen", "ejerforening", "grundejerforeningen", "grundejerforening",
        "haveforeningen", "forening", "foreningen", "boligforening", "boligforeningen", "afdeling",
    };

    /// <summary>Organisationsord der er en del af navnet, men bruges som præfiks i domæner (fx abparkalleen.dk).</summary>
    private static readonly Dictionary<string, string> OrgPrefixes = new()
    {
        ["andelsboligforeningen"] = "ab", ["ejerforeningen"] = "ef", ["grundejerforeningen"] = "gf", ["haveforeningen"] = "hf",
    };

    /// <summary>Udvider forkortelser og fjerner selskabsform og "v/ ejer". "A/B Parkalléen" → "andelsboligforeningen Parkalléen".</summary>
    public static string Clean(string name)
    {
        var s = " " + (name ?? "") + " ";
        s = OwnerSuffix.Replace(s, " ");
        foreach (var (p, r) in Abbreviations) s = p.Replace(s, r);
        s = LegalForms.Replace(s, " ");
        return string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim(' ', ',', '-', '.');
    }

    /// <summary>
    /// ASCII-foldning: "Frisør Café" → "frisoer cafe". Med <paramref name="simple"/> bliver ø → o, æ → ae, å → a ("frisor cafe").
    /// Alt andet end bogstaver/tal bliver mellemrum.
    /// </summary>
    public static string Fold(string s, bool simple = false)
    {
        s = (s ?? "").ToLowerInvariant()
            .Replace("æ", "ae").Replace("ä", "ae")
            .Replace("ø", simple ? "o" : "oe").Replace("ö", simple ? "o" : "oe")
            .Replace("å", simple ? "a" : "aa")
            .Replace("ü", "u").Replace("ß", "ss").Replace("&", " og ");
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(ch is >= 'a' and <= 'z' or >= '0' and <= '9' ? ch : ' ');
        }
        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Sammenligningsnøgle for ét ord: samler stavevarianter (aa/å/a, oe/ø/o, ae/æ/e). "koebenhavn", "kobenhavn" og "københavn" → samme nøgle.</summary>
    public static string Key(string token)
    {
        var t = Fold(token).Replace(" ", "");
        return t.Replace("aa", "a").Replace("oe", "o").Replace("ae", "e").Replace("ue", "u");
    }

    /// <summary>Alle ord i navnet efter udvidelse af forkortelser og fjernelse af selskabsform, ASCII-foldet.</summary>
    public static List<string> Tokens(string name) => Fold(Clean(name)).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();

    /// <summary>De ord der kendetegner virksomheden (uden fyldord, selskabsform og "forening").</summary>
    public static List<string> SignificantTokens(string name)
        => Tokens(name).Where(t => (t.Length >= 2 || t.All(char.IsDigit)) && !WeakWords.Contains(t)).Distinct().ToList();

    /// <summary>To ord er "ens" hvis nøglerne er ens, eller de kun afviger med en lille stavefejl (1 tegn ved 5-8 bogstaver, 2 tegn ved 9+).</summary>
    public static bool TokenMatches(string a, string b)
    {
        if (a == b) return true;
        var ka = Key(a);
        var kb = Key(b);
        if (ka == kb) return true;
        var len = Math.Min(ka.Length, kb.Length);
        var maxEdits = len >= 9 ? 2 : len >= 5 ? 1 : 0;
        if (maxEdits == 0 || Math.Abs(ka.Length - kb.Length) > maxEdits) return false;
        if (ka.Any(char.IsDigit) || kb.Any(char.IsDigit)) return false; // tal skal være ens
        return Math.Min(Levenshtein(Fold(a), Fold(b)), Levenshtein(ka, kb)) <= maxEdits;
    }

    /// <summary>Hvor stor en andel (0-1) af virksomhedens kendetegnende ord der findes i teksten (tolerant over for stavefejl).</summary>
    public static double Coverage(string businessName, string text)
    {
        var tokens = SignificantTokens(businessName);
        if (tokens.Count == 0) return 0;
        var textTokens = new HashSet<string>(Fold(text).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        var textKeys = new HashSet<string>(textTokens.Select(Key));
        var hits = 0;
        foreach (var t in tokens)
        {
            if (textTokens.Contains(t) || textKeys.Contains(Key(t))) { hits++; continue; }
            if (t.Length >= 5 && textTokens.Any(w => Math.Abs(w.Length - t.Length) <= 2 && TokenMatches(t, w))) { hits++; continue; }
            // Sammenskrevet i teksten/domænet: "frisoercarl"
            if (t.Length >= 4 && textTokens.Any(w => w.Length > t.Length && w.Contains(t))) hits++;
        }
        return (double)hits / tokens.Count;
    }

    /// <summary>Navnelighed (0-1) mellem to virksomhedsnavne – symmetrisk, tolerant over for forkortelser, stavevarianter og selskabsform.</summary>
    public static double Similarity(string a, string b)
    {
        var ta = SignificantTokens(a);
        var tb = SignificantTokens(b);
        if (ta.Count == 0 || tb.Count == 0) return 0;
        var used = new bool[tb.Count];
        var matched = 0;
        foreach (var t in ta)
        {
            for (var i = 0; i < tb.Count; i++)
            {
                if (used[i] || !TokenMatches(t, tb[i])) continue;
                used[i] = true;
                matched++;
                break;
            }
        }
        var dice = 2.0 * matched / (ta.Count + tb.Count);
        var ca = string.Concat(ta.Select(Key));
        var cb = string.Concat(tb.Select(Key));
        var compact = 1.0 - (double)Levenshtein(ca, cb) / Math.Max(ca.Length, cb.Length);
        return Math.Round(Math.Max(dice, compact), 3);
    }

    /// <summary>Navnevarianter til websøgning: original, med udvidede forkortelser, uden selskabsform/organisationsord og uden specialtegn.</summary>
    public static List<string> SearchVariants(string name)
    {
        var list = new List<string>();
        void Add(string? v)
        {
            v = v?.Trim();
            if (!string.IsNullOrWhiteSpace(v) && !list.Any(x => string.Equals(x, v, StringComparison.OrdinalIgnoreCase))) list.Add(v);
        }
        var display = OwnerSuffix.Replace(" " + name + " ", " ").Trim();
        display = LegalForms.Replace(" " + display + " ", " ").Trim(' ', ',', '-');
        display = string.Join(' ', display.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Add(display);
        var cleaned = Clean(name);
        Add(cleaned.Length > 0 ? char.ToUpper(cleaned[0]) + cleaned[1..] : cleaned);
        var core = string.Join(' ', cleaned.Split(' ').Where(w => !WeakWords.Contains(Fold(w))));
        Add(core);
        var ascii = Fold(core, simple: true);
        if (!string.Equals(ascii, Fold(core), StringComparison.Ordinal) || core.Any(c => c > 127)) Add(ascii);
        return list;
    }

    /// <summary>"Frisør Carl ApS" → frisoercarl.dk, frisorcarl.dk, frisoer-carl.dk, frisor-carl.dk. "A/B Parkalléen" → parkalleen.dk, abparkalleen.dk …</summary>
    public static List<string> DomainGuesses(string name, int max = 8)
    {
        var cleaned = Clean(name);
        var result = new List<string>();
        var prefixes = new List<string>();
        foreach (var simple in new[] { false, true })
        {
            var words = Fold(cleaned, simple).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
            foreach (var w in words) if (OrgPrefixes.TryGetValue(w, out var p) && !prefixes.Contains(p)) prefixes.Add(p);
            var core = words.Where(w => !WeakWords.Contains(w)).ToList();
            if (core.Count == 0) continue;
            result.Add(string.Concat(core));
            if (core.Count > 1) result.Add(string.Join('-', core));
        }
        var stems = result.Distinct().ToList();
        foreach (var p in prefixes)
            foreach (var s in stems.Where(s => !s.Contains('-')).ToList()) stems.Add(p + s);
        return stems.Where(s => s.Length is >= 3 and <= 63).Distinct().Select(s => s + ".dk").Take(max).ToList();
    }

    /// <summary>Det kendetegnende navn sammenskrevet ("parkalleen"), til at sammenligne med domænenavne.</summary>
    public static string CompactCore(string name) => string.Concat(SignificantTokens(name));

    /// <summary>Kun cifre; de sidste 8 for danske telefonnumre.</summary>
    public static string? PhoneDigits(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var d = new string(phone.Where(char.IsDigit).ToArray());
        if (d.Length > 8 && (d.StartsWith("45") || d.StartsWith("0045"))) d = d[^8..];
        return d.Length == 8 ? d : null;
    }

    /// <summary>"Sifs Plads 7, 2. th" → ("sifs plads", "7"). Uden husnummer: ("sifs plads", null).</summary>
    public static (string Street, string? Number) SplitStreet(string? street)
    {
        if (string.IsNullOrWhiteSpace(street)) return ("", null);
        var s = street.Split(',')[0].Trim();
        var m = StreetNumberRegex().Match(s);
        return m.Success ? (Fold(m.Groups[1].Value), m.Groups[2].Value.ToLowerInvariant()) : (Fold(s), null);
    }

    [GeneratedRegex(@"^(.*?\D)\s+(\d{1,4}\s?[A-Za-z]?)\b")]
    private static partial Regex StreetNumberRegex();

    public static int Levenshtein(string a, string b)
    {
        if (a.Length == 0) return b.Length;
        if (b.Length == 0) return a.Length;
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) prev[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (var j = 1; j <= b.Length; j++)
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            (prev, cur) = (cur, prev);
        }
        return prev[b.Length];
    }
}
