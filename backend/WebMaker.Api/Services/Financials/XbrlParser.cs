using System.Globalization;
using System.Xml.Linq;

namespace WebMaker.Api.Services.Financials;

public record ParsedFinancials(
    int? Year,
    DateTime? PeriodStart,
    DateTime? PeriodEnd,
    decimal? Revenue,
    decimal? GrossProfit,
    decimal? NetProfit,
    decimal? Equity,
    int? Employees);

/// <summary>
/// Udtrækker nøgletal fra danske årsrapporter i XBRL (xml) eller inline-XBRL (xhtml),
/// som de offentliggøres af Erhvervsstyrelsen. Bruger taksonomien fsa (http://xbrl.dcca.dk/fsa).
/// </summary>
public static class XbrlParser
{
    private static readonly string[] RevenueNames = { "Revenue", "RevenueFromContractsWithCustomers", "Nettoomsaetning" };
    private static readonly string[] GrossProfitNames = { "GrossProfitLoss", "GrossResult", "GrossProfit" };
    private static readonly string[] NetProfitNames = { "ProfitLoss", "ProfitLossForTheYear" };
    private static readonly string[] EquityNames = { "Equity" };
    private static readonly string[] EmployeeNames = { "AverageNumberOfEmployees", "NumberOfEmployees" };

    private record Ctx(string Id, DateTime? Start, DateTime? End, bool HasDimensions);
    private record Fact(string Name, string ContextRef, decimal Value);

    public static ParsedFinancials? Parse(string xml)
    {
        XDocument doc;
        try { doc = XDocument.Parse(xml, LoadOptions.None); }
        catch { return null; }

        var contexts = new Dictionary<string, Ctx>();
        foreach (var c in doc.Descendants().Where(e => e.Name.LocalName == "context"))
        {
            var id = (string?)c.Attribute("id");
            if (id == null) continue;
            var period = c.Elements().FirstOrDefault(e => e.Name.LocalName == "period");
            DateTime? start = ParseDate(period?.Elements().FirstOrDefault(e => e.Name.LocalName == "startDate")?.Value);
            DateTime? end = ParseDate(period?.Elements().FirstOrDefault(e => e.Name.LocalName == "endDate")?.Value)
                            ?? ParseDate(period?.Elements().FirstOrDefault(e => e.Name.LocalName == "instant")?.Value);
            var hasDims = c.Descendants().Any(e => e.Name.LocalName is "segment" or "scenario");
            contexts[id] = new Ctx(id, start, end, hasDims);
        }
        if (contexts.Count == 0) return null;

        var facts = new List<Fact>();
        var isInline = doc.Descendants().Any(e => e.Name.LocalName == "nonFraction");
        if (isInline)
        {
            foreach (var nf in doc.Descendants().Where(e => e.Name.LocalName == "nonFraction"))
            {
                var name = LocalPart((string?)nf.Attribute("name"));
                var ctx = (string?)nf.Attribute("contextRef");
                if (name == null || ctx == null) continue;
                var val = ParseInlineNumber(nf.Value, (string?)nf.Attribute("format"));
                if (val == null) continue;
                if (int.TryParse((string?)nf.Attribute("scale"), out var scale) && scale != 0) val *= (decimal)Math.Pow(10, scale);
                if ((string?)nf.Attribute("sign") == "-") val = -val;
                facts.Add(new Fact(name, ctx, val.Value));
            }
        }
        else
        {
            foreach (var el in doc.Root!.Elements())
            {
                var ctx = (string?)el.Attribute("contextRef");
                if (ctx == null) continue;
                if (decimal.TryParse(el.Value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
                    facts.Add(new Fact(el.Name.LocalName, ctx, v));
            }
        }
        if (facts.Count == 0) return null;

        // Seneste periode uden dimensioner = indeværende år for selskabet som helhed
        DateTime? currentEnd = contexts.Values.Where(c => !c.HasDimensions && c.End.HasValue).Select(c => c.End).Max();
        if (currentEnd == null) return null;

        decimal? Pick(string[] names, bool duration)
        {
            foreach (var n in names)
            {
                var f = facts
                    .Where(x => x.Name == n && contexts.TryGetValue(x.ContextRef, out var c) && !c.HasDimensions && c.End == currentEnd && (c.Start.HasValue == duration || !duration))
                    .Select(x => (decimal?)x.Value).FirstOrDefault();
                if (f.HasValue) return f;
            }
            return null;
        }

        var periodStart = contexts.Values.Where(c => !c.HasDimensions && c.End == currentEnd && c.Start.HasValue).Select(c => c.Start).Min();
        var emp = Pick(EmployeeNames, true);
        return new ParsedFinancials(
            currentEnd.Value.Year,
            periodStart,
            currentEnd,
            Pick(RevenueNames, true),
            Pick(GrossProfitNames, true),
            Pick(NetProfitNames, true),
            Pick(EquityNames, false),
            emp.HasValue ? (int)Math.Round(emp.Value) : null);
    }

    private static string? LocalPart(string? qname) => qname == null ? null : qname.Contains(':') ? qname[(qname.IndexOf(':') + 1)..] : qname;

    private static DateTime? ParseDate(string? s)
        => DateTime.TryParse(s?.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var d) ? d.Date : null;

    public static decimal? ParseInlineNumber(string text, string? format)
    {
        var t = new string(text.Where(c => char.IsDigit(c) || c is '.' or ',').ToArray());
        if (t.Length == 0) return text.Trim() is "-" or "–" ? 0 : null;
        var f = format?.ToLowerInvariant() ?? "";
        var commaDecimal = f.Contains("commadecimal") || f.Contains("comma-decimal") || f.Contains("spacecomma") || f.Contains("dotcomma");
        if (format == null || !(f.Contains("decimal") || f.Contains("comma") || f.Contains("dot")))
        {
            // Gæt: dansk format "1.234.567" eller "1.234,50"
            var lastDot = t.LastIndexOf('.');
            var lastComma = t.LastIndexOf(',');
            commaDecimal = lastComma > lastDot || (lastDot >= 0 && t.Length - lastDot - 1 == 3 && lastComma < 0);
        }
        t = commaDecimal ? t.Replace(".", "").Replace(',', '.') : t.Replace(",", "");
        return decimal.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
    }
}
