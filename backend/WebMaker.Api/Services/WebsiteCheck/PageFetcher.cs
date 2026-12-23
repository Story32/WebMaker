using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Text.RegularExpressions;

namespace WebMaker.Api.Services.WebsiteCheck;

public enum FetchError { None, DnsNotFound, DnsFailed, Timeout, ConnectFailed, Tls, HttpError, TooManyRedirects, Other }

public record FetchedPage(
    string RequestedUrl, string? FinalUrl, int? StatusCode, IReadOnlyList<string> Redirects, FetchError Error, string? ErrorDetail, string Html)
{
    public bool Ok => Error == FetchError.None && StatusCode is >= 200 and < 400;
    public string? FinalHost => Uri.TryCreate(FinalUrl ?? RequestedUrl, UriKind.Absolute, out var u) ? u.Host.ToLowerInvariant() : null;

    public string Describe() => Error switch
    {
        FetchError.None => $"HTTP {StatusCode}",
        FetchError.HttpError => $"HTTP {StatusCode}",
        FetchError.DnsNotFound => "domænet findes ikke",
        FetchError.DnsFailed => "DNS-fejl",
        FetchError.Timeout => "timeout",
        FetchError.ConnectFailed => "ingen forbindelse",
        FetchError.Tls => "certifikat-/TLS-fejl",
        FetchError.TooManyRedirects => "for mange viderestillinger",
        _ => ErrorDetail ?? "fejl"
    };
}

public interface IPageFetcher
{
    Task<FetchedPage> FetchAsync(string url, CancellationToken ct = default);
}

/// <summary>Kastes fra forbindelses-callbacken, når DoH siger at domænet ikke findes.</summary>
public class DnsLookupException(string host, DnsOutcome outcome) : Exception($"{host}: {DohResolver.Label(outcome)}")
{
    public DnsOutcome Outcome { get; } = outcome;
}

/// <summary>
/// Henter en side og følger selv viderestillinger (så kæden kan dokumenteres), inkl. &lt;meta refresh&gt;.
/// Navneopslag sker via DNS-over-HTTPS (se <see cref="ConnectViaDoh"/>).
/// </summary>
public partial class PageFetcher : IPageFetcher
{
    private readonly HttpClient _http;
    private const int MaxRedirects = 6;
    private const int MaxBytes = 400_000;

    public PageFetcher(HttpClient http)
    {
        _http = http;
        _http.Timeout = Timeout.InfiniteTimeSpan; // styres pr. kald
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; WebMakerCheck/2.0)");
        _http.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml;q=0.9,*/*;q=0.5");
        _http.DefaultRequestHeaders.AcceptLanguage.ParseAdd("da-DK,da;q=0.9,en;q=0.5");
    }

    public async Task<FetchedPage> FetchAsync(string url, CancellationToken ct = default)
    {
        var redirects = new List<string>();
        var current = url;
        var metaRefreshUsed = false;
        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(10));
            try
            {
                using var res = await _http.GetAsync(current, HttpCompletionOption.ResponseHeadersRead, cts.Token);
                var code = (int)res.StatusCode;
                if (code is >= 300 and < 400 && res.Headers.Location != null)
                {
                    var next = new Uri(new Uri(current), res.Headers.Location).ToString();
                    redirects.Add(next);
                    current = next;
                    continue;
                }
                var html = code < 400 ? await ReadLimitedAsync(res, cts.Token) : "";
                if (code >= 400) return new(url, current, code, redirects, FetchError.HttpError, null, html);

                // Videresendelse via <meta http-equiv="refresh"> (bruges ofte af parkerings- og "videresend domæne"-tjenester)
                if (!metaRefreshUsed && html.Length < 20_000 && MetaRefresh().Match(html) is { Success: true } m
                    && Uri.TryCreate(new Uri(current), WebUtility.HtmlDecode(m.Groups[1].Value.Trim('\'', '"', ' ')), out var target)
                    && target.Scheme.StartsWith("http") && target.ToString() != current)
                {
                    metaRefreshUsed = true;
                    redirects.Add(target.ToString());
                    current = target.ToString();
                    continue;
                }
                return new(url, current, code, redirects, FetchError.None, null, html);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                return new(url, current, null, redirects, FetchError.Timeout, null, "");
            }
            catch (HttpRequestException ex)
            {
                return new(url, current, null, redirects, Classify(ex), Innermost(ex).Message, "");
            }
            catch (Exception ex) when (ex is UriFormatException or InvalidOperationException or NotSupportedException)
            {
                return new(url, current, null, redirects, FetchError.Other, ex.Message, "");
            }
        }
        return new(url, current, null, redirects, FetchError.TooManyRedirects, null, "");
    }

    private static Exception Innermost(Exception ex)
    {
        while (ex.InnerException != null) ex = ex.InnerException;
        return ex;
    }

    public static FetchError Classify(Exception ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
        {
            if (e is DnsLookupException d) return d.Outcome is DnsOutcome.NxDomain or DnsOutcome.NoRecords ? FetchError.DnsNotFound : FetchError.DnsFailed;
            if (e is AuthenticationException) return FetchError.Tls;
            if (e is SocketException se)
                return se.SocketErrorCode is SocketError.HostNotFound or SocketError.NoData ? FetchError.DnsNotFound
                    : se.SocketErrorCode == SocketError.TimedOut ? FetchError.Timeout : FetchError.ConnectFailed;
        }
        return FetchError.ConnectFailed;
    }

    private static async Task<string> ReadLimitedAsync(HttpResponseMessage res, CancellationToken ct)
    {
        await using var s = await res.Content.ReadAsStreamAsync(ct);
        var buf = new byte[MaxBytes];
        var total = 0;
        int n;
        while (total < MaxBytes && (n = await s.ReadAsync(buf.AsMemory(total, MaxBytes - total), ct)) > 0) total += n;
        var charset = res.Content.Headers.ContentType?.CharSet?.Trim('"').ToLowerInvariant();
        var enc = charset is "iso-8859-1" or "latin1" or "windows-1252" ? Encoding.Latin1 : Encoding.UTF8;
        return enc.GetString(buf, 0, total);
    }

    /// <summary>Forbindelses-callback: navneopslag via DoH. Kun hvis DoH selv fejler, bruges systemets DNS som reserve.</summary>
    public static Func<SocketsHttpConnectionContext, CancellationToken, ValueTask<Stream>> ConnectViaDoh(IDnsResolver dns) => async (ctx, ct) =>
    {
        var host = ctx.DnsEndPoint.Host;
        IPAddress[] ips;
        var r = await dns.ResolveAsync(host, ct);
        if (r.Outcome == DnsOutcome.Exists) ips = r.Addresses.ToArray();
        else if (r.Outcome is DnsOutcome.NxDomain or DnsOutcome.NoRecords) throw new DnsLookupException(host, r.Outcome);
        else ips = await Dns.GetHostAddressesAsync(host, ct);

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(ips, ctx.DnsEndPoint.Port, ct);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    };

    [GeneratedRegex(@"<meta[^>]+http-equiv\s*=\s*[""']?refresh[""']?[^>]*content\s*=\s*[""']?\s*\d+\s*;\s*url\s*=\s*([^""'>]+)", RegexOptions.IgnoreCase)]
    private static partial Regex MetaRefresh();
}
