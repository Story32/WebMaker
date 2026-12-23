namespace WebMaker.Api.Services.WebsiteCheck;

public enum UrlKind
{
    /// <summary>Virksomhedens eget domæne.</summary>
    Official,
    /// <summary>Egen hjemmeside på et gratis platform-domæne (fx navn.wixsite.com) – tæller som hjemmeside.</summary>
    HostedSite,
    /// <summary>Profil på et socialt medie.</summary>
    Social,
    /// <summary>Booking-/bestillings-/beboerportal hos en tredjepart – ikke en hjemmeside.</summary>
    Platform,
    /// <summary>Katalog, CVR-opslag, anmeldelser, kort – ikke virksomhedens egen side.</summary>
    Directory
}

public static class UrlClassifier
{
    private static readonly string[] SocialHosts =
    {
        "facebook.com", "fb.com", "fb.me", "instagram.com", "linkedin.com", "tiktok.com", "youtube.com", "youtu.be", "twitter.com", "x.com",
        "pinterest.com", "pinterest.dk", "snapchat.com", "threads.net",
    };

    private static readonly string[] HostedSiteHosts =
    {
        "wixsite.com", "simplesite.com", "simplesite.dk", "webnode.dk", "webnode.com", "webnode.page", "jimdosite.com", "jimdofree.com", "jimdo.com",
        "weebly.com", "godaddysites.com", "mystrikingly.com", "site123.me", "wordpress.com", "blogspot.com", "square.site", "business.site",
        "one.page", "carrd.co", "webflow.io", "squarespace.com", "123hjemmeside.dk", "hjemmeside.dk",
    };

    private static readonly string[] PlatformHosts =
    {
        "probo.dk", "planway.com", "planway.dk", "bookbutler.dk", "booksy.com", "fresha.com", "just-eat.dk", "wolt.com", "hungry.dk",
        "airbnb.dk", "airbnb.com", "booking.com", "boligportal.dk", "ebooking.dk", "onlinebooq.dk", "timebestilling.dk", "smartbook.dk",
        "linktr.ee", "beacons.ai", "dinbooking.dk", "minbooking.dk", "e-conomic.dk", "ordrestyring.dk",
    };

    private static readonly string[] DirectoryHosts =
    {
        "krak.dk", "degulesider.dk", "proff.dk", "cvr.dk", "virk.dk", "cvrapi.dk", "datacvr.virk.dk", "findsmiley.dk", "trustpilot.com", "trustpilot.dk",
        "yelp.com", "yelp.dk", "tripadvisor.com", "tripadvisor.dk", "google.com", "google.dk", "maps.app.goo.gl", "goo.gl", "g.page", "apple.com",
        "eniro.dk", "118.dk", "kompass.com", "firmaer.dk", "ownr.dk", "bizzdo.com", "find-virksomhed.dk", "infobel.com", "cybo.com", "hitta.se",
        "boliga.dk", "boligsiden.dk", "bbr.dk", "ois.dk", "wikipedia.org", "openstreetmap.org", "mapcarta.com", "bing.com", "kort.dk",
        "legal360.dk", "danskeboligselskaber.dk", "andelsboligforeninger.dk", "firmainfo.dk", "dk.top-rated.online", "dk.kompass.com",
        "reco.dk", "anmeld.dk", "anmeldelser.dk", "trustscore.dk", "dk.trustpilot.com", "brancheinfo.dk", "erhvervsguiden.dk", "dinby.dk",
        "dk.bizdirlib.com", "dk.cybo.com", "bedst.dk", "3byggetilbud.dk", "byggetilbud.dk", "håndværker.dk", "xn--hndvrker-9za8l.dk",
        "malerguide.dk", "123haandvaerker.dk", "tjekdinpris.dk", "anbefal.dk", "byggeri.dk", "tjenester.dk", "fagfolk.dk",
    };

    private static IReadOnlyList<string> _extraDirectory = Array.Empty<string>();

    /// <summary>Ekstra katalogdomæner fra konfigurationen (WebMaker:Verification:ExtraDirectoryHosts).</summary>
    public static void Configure(IEnumerable<string>? extraDirectoryHosts)
        => _extraDirectory = (extraDirectoryHosts ?? Enumerable.Empty<string>()).Select(h => h.Trim().ToLowerInvariant()).Where(h => h.Length > 0).ToList();

    public static string? Host(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        if (!url.Contains("://")) url = "https://" + url;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return null;
        var h = u.Host.ToLowerInvariant().TrimStart('.');
        return h.StartsWith("www.") ? h[4..] : h;
    }

    /// <summary>"abparkalleen.probo.dk" → "probo.dk".</summary>
    public static string RegistrableDomain(string host)
    {
        var parts = host.ToLowerInvariant().Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length <= 2) return host.ToLowerInvariant();
        var two = string.Join('.', parts[^2..]);
        // "co.uk", "com.au" o.l.
        return parts[^2] is "co" or "com" or "org" or "net" && parts[^1].Length == 2 ? string.Join('.', parts[^3..]) : two;
    }

    private static bool Matches(string host, IEnumerable<string> list) => list.Any(h => host == h || host.EndsWith("." + h));

    public static UrlKind Classify(string url)
    {
        var host = Host(url);
        if (host == null) return UrlKind.Directory;
        if (Matches(host, SocialHosts)) return UrlKind.Social;
        if (Matches(host, HostedSiteHosts)) return UrlKind.HostedSite;
        if (Matches(host, PlatformHosts)) return UrlKind.Platform;
        if (Matches(host, DirectoryHosts) || Matches(host, _extraDirectory)) return UrlKind.Directory;
        if (host.StartsWith("maps.") || host.Contains("google.")) return UrlKind.Directory;
        return UrlKind.Official;
    }

    public static string Label(UrlKind k) => k switch
    {
        UrlKind.Official => "Eget domæne",
        UrlKind.HostedSite => "Hjemmeside på platform-domæne",
        UrlKind.Social => "Socialt medie",
        UrlKind.Platform => "Tredjepartsplatform",
        _ => "Katalog/opslagsside"
    };

    /// <summary>Prioritet ved valg mellem kandidater: officielle websites først, kataloger aldrig.</summary>
    public static int Priority(UrlKind k) => k switch
    {
        UrlKind.Official => 0,
        UrlKind.HostedSite => 1,
        UrlKind.Platform => 2,
        UrlKind.Social => 3,
        _ => 9
    };
}
