using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace WebMaker.Api.Services.WebsiteCheck;

public enum DnsOutcome
{
    /// <summary>Domænet findes og har en IP-adresse.</summary>
    Exists,
    /// <summary>NXDOMAIN – domænet findes ikke.</summary>
    NxDomain,
    /// <summary>Domænet findes, men har ingen A/AAAA-records (fx kun MX).</summary>
    NoRecords,
    /// <summary>DNS-serveren svarede ikke i tide.</summary>
    Timeout,
    /// <summary>Anden fejl (SERVFAIL, netværk, ugyldigt svar).</summary>
    Error
}

public record DnsResult(DnsOutcome Outcome, IReadOnlyList<IPAddress> Addresses, string? Detail = null)
{
    public bool IsFailure => Outcome is DnsOutcome.Timeout or DnsOutcome.Error;
}

public interface IDnsResolver
{
    Task<DnsResult> ResolveAsync(string host, CancellationToken ct = default);
}

/// <summary>
/// DNS-opslag via DNS-over-HTTPS (Cloudflare, med Google som reserve) – ikke internetudbyderens DNS, som hos nogle
/// udbydere svarer med en reklameside-IP for domæner der ikke findes. Resultater caches i 10 minutter.
/// </summary>
public class DohResolver : IDnsResolver
{
    private readonly IHttpClientFactory _factory;
    private readonly IReadOnlyList<string> _servers;
    private static readonly ConcurrentDictionary<string, (DateTime Expires, DnsResult Result)> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(10);
    public const string HttpClientName = "doh";

    public DohResolver(IHttpClientFactory factory, IOptions<WebMakerOptions> opt)
    {
        _factory = factory;
        _servers = opt.Value.Verification.EffectiveDohServers;
    }

    public async Task<DnsResult> ResolveAsync(string host, CancellationToken ct = default)
    {
        host = host.Trim().TrimEnd('.').ToLowerInvariant();
        if (IPAddress.TryParse(host, out var ip)) return new(DnsOutcome.Exists, new[] { ip });
        if (Cache.TryGetValue(host, out var c) && c.Expires > DateTime.UtcNow) return c.Result;

        DnsResult? last = null;
        foreach (var server in _servers)
        {
            var a = await QueryAsync(server, host, "A", ct);
            if (a.Outcome == DnsOutcome.NoRecords)
            {
                var aaaa = await QueryAsync(server, host, "AAAA", ct);
                if (aaaa.Outcome == DnsOutcome.Exists) a = aaaa;
            }
            last = a;
            if (!a.IsFailure) break; // næste server kun ved fejl/timeout
        }
        var result = last ?? new DnsResult(DnsOutcome.Error, Array.Empty<IPAddress>(), "Ingen DNS-servere konfigureret");
        if (!result.IsFailure) Cache[host] = (DateTime.UtcNow.Add(CacheTtl), result);
        return result;
    }

    private async Task<DnsResult> QueryAsync(string server, string host, string type, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            var http = _factory.CreateClient(HttpClientName);
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{server}?name={Uri.EscapeDataString(host)}&type={type}");
            req.Headers.Accept.ParseAdd("application/dns-json");
            using var res = await http.SendAsync(req, cts.Token);
            if (!res.IsSuccessStatusCode) return new(DnsOutcome.Error, Array.Empty<IPAddress>(), $"DoH HTTP {(int)res.StatusCode}");
            return Parse(await res.Content.ReadAsStringAsync(cts.Token));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new(DnsOutcome.Timeout, Array.Empty<IPAddress>(), "DNS-opslaget tog for lang tid");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            return new(DnsOutcome.Error, Array.Empty<IPAddress>(), ex.Message);
        }
    }

    /// <summary>Fortolker et DNS-JSON-svar (RFC 8427-lignende format brugt af Cloudflare og Google).</summary>
    public static DnsResult Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var status = root.TryGetProperty("Status", out var s) && s.TryGetInt32(out var st) ? st : -1;
        switch (status)
        {
            case 3: return new(DnsOutcome.NxDomain, Array.Empty<IPAddress>());
            case 0: break;
            case 2: return new(DnsOutcome.Error, Array.Empty<IPAddress>(), "SERVFAIL");
            default: return new(DnsOutcome.Error, Array.Empty<IPAddress>(), $"DNS-status {status}");
        }
        var ips = new List<IPAddress>();
        if (root.TryGetProperty("Answer", out var answers) && answers.ValueKind == JsonValueKind.Array)
            foreach (var a in answers.EnumerateArray())
            {
                var type = a.TryGetProperty("type", out var t) && t.TryGetInt32(out var ti) ? ti : 0;
                if (type is 1 or 28 && a.TryGetProperty("data", out var d) && IPAddress.TryParse(d.GetString(), out var ip)) ips.Add(ip);
            }
        return ips.Count > 0 ? new(DnsOutcome.Exists, ips) : new(DnsOutcome.NoRecords, ips);
    }

    public static string Label(DnsOutcome o) => o switch
    {
        DnsOutcome.Exists => "findes",
        DnsOutcome.NxDomain => "findes ikke (NXDOMAIN)",
        DnsOutcome.NoRecords => "ingen adresse-records",
        DnsOutcome.Timeout => "DNS-timeout",
        _ => "DNS-fejl"
    };
}
