using System.Globalization;
using System.Net;
using System.Text;
using WebMaker.Api.Data;

namespace WebMaker.Api.Services.Sites;

public record RenderContext(
    string Slug,
    SiteStatus Status,
    string BaseUrl,
    string SellerName,
    string SellerCompany,
    string? SellerPhone,
    bool FormSent = false,
    bool IsPreview = false,
    string? FormPath = null);

/// <summary>Renderer en komplet, hurtig og mobilvenlig side som ren HTML (ingen JavaScript nødvendig).</summary>
public static class SiteRenderer
{
    private static string E(string? s) => WebUtility.HtmlEncode(s ?? "");

    public static string Render(SiteContent c, RenderContext ctx)
    {
        var primary = SafeColor(c.PrimaryColor, "#1f2937");
        var accent = SafeColor(c.AccentColor, "#2563eb");
        var url = $"{ctx.BaseUrl.TrimEnd('/')}/s/{ctx.Slug}";
        var formPath = ctx.FormPath ?? $"/s/{ctx.Slug}/contact";
        var tel = c.Phone == null ? null : "tel:+45" + new string(c.Phone.Where(char.IsDigit).ToArray()).TrimStart('0').PadLeft(8, '0')[^8..];
        var address = string.Join(", ", new[] { c.Street, $"{c.PostalCode} {c.City}".Trim() }.Where(s => !string.IsNullOrWhiteSpace(s)));
        var mapsLink = address.Length > 0 ? "https://www.google.com/maps/search/?api=1&query=" + Uri.EscapeDataString($"{c.BusinessName}, {address}") : null;
        var isDraft = ctx.Status != SiteStatus.Live;

        var sb = new StringBuilder(24_000);
        sb.Append($$"""
<!doctype html>
<html lang="da">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>{{E(c.BusinessName)}}{{(string.IsNullOrWhiteSpace(c.City) ? "" : " – " + E(c.City))}}</title>
<meta name="description" content="{{E(c.SeoDescription)}}">
{{(isDraft ? "<meta name=\"robots\" content=\"noindex,nofollow\">" : "")}}
<meta property="og:title" content="{{E(c.BusinessName)}}">
<meta property="og:description" content="{{E(c.HeroTitle)}}">
<meta property="og:type" content="website">
<meta property="og:url" content="{{E(url)}}">
{{(c.HeroImageUrl != null ? $"<meta property=\"og:image\" content=\"{E(c.HeroImageUrl)}\">" : "")}}
<meta name="theme-color" content="{{primary}}">
<link rel="icon" href="data:image/svg+xml,<svg xmlns=%22http://www.w3.org/2000/svg%22 viewBox=%220 0 100 100%22><text y=%22.9em%22 font-size=%2290%22>{{Uri.EscapeDataString(c.Icon)}}</text></svg>">
<style>
:root{--p:{{primary}};--a:{{accent}};--ink:#1b1d21;--muted:#5d6470;--bg:#ffffff;--soft:#f5f5f2;--r:14px}
*{box-sizing:border-box}html{scroll-behavior:smooth}
body{margin:0;font-family:-apple-system,BlinkMacSystemFont,"Segoe UI",Roboto,Inter,Helvetica,Arial,sans-serif;color:var(--ink);background:var(--bg);line-height:1.6;-webkit-font-smoothing:antialiased}
a{color:inherit}img{max-width:100%;display:block}
.wrap{max-width:1120px;margin:0 auto;padding:0 22px}
.draft{background:#111;color:#fff;font-size:14px;text-align:center;padding:9px 14px}
.draft b{color:#ffd166}
header.nav{position:sticky;top:0;z-index:20;background:rgba(255,255,255,.92);backdrop-filter:saturate(180%) blur(10px);border-bottom:1px solid rgba(0,0,0,.06)}
.nav .wrap{display:flex;align-items:center;justify-content:space-between;height:66px;gap:16px}
.brand{display:flex;align-items:center;gap:10px;font-weight:750;font-size:19px;text-decoration:none;letter-spacing:-.01em}
.mark{width:36px;height:36px;border-radius:10px;background:var(--p);color:#fff;display:grid;place-items:center;font-size:18px}
.nav nav{display:flex;gap:22px;font-size:15px}.nav nav a{text-decoration:none;color:var(--muted)}.nav nav a:hover{color:var(--ink)}
.btn{display:inline-flex;align-items:center;gap:8px;padding:13px 22px;border-radius:999px;font-weight:650;text-decoration:none;border:0;cursor:pointer;font-size:16px;transition:transform .15s,box-shadow .15s}
.btn:hover{transform:translateY(-1px);box-shadow:0 8px 20px rgba(0,0,0,.15)}
.btn-a{background:var(--a);color:#fff}.btn-w{background:#fff;color:var(--ink)}.btn-o{background:transparent;color:#fff;box-shadow:inset 0 0 0 2px rgba(255,255,255,.6)}
.btn-sm{padding:9px 16px;font-size:14px}
.hero{position:relative;color:#fff;background:var(--p);overflow:hidden}
.hero::before{content:"";position:absolute;inset:0;background:radial-gradient(1000px 500px at 85% -10%,color-mix(in srgb,var(--a) 55%,transparent),transparent 60%),radial-gradient(700px 400px at -10% 110%,rgba(255,255,255,.10),transparent 60%)}
.hero.img{background:#000 center/cover no-repeat}
.hero.img::before{background:linear-gradient(100deg,rgba(0,0,0,.72),rgba(0,0,0,.25))}
.hero .wrap{position:relative;padding:96px 22px 104px;display:grid;grid-template-columns:1.3fr .7fr;gap:40px;align-items:center}
.eyebrow{display:inline-block;font-size:13px;letter-spacing:.12em;text-transform:uppercase;opacity:.85;margin-bottom:14px}
.hero h1{font-size:clamp(34px,5.2vw,60px);line-height:1.05;margin:0 0 18px;letter-spacing:-.025em;font-weight:800}
.hero p{font-size:clamp(17px,2vw,20px);opacity:.9;margin:0 0 30px;max-width:560px}
.hero .ctas{display:flex;gap:12px;flex-wrap:wrap}
.badge{justify-self:end;width:min(300px,100%);aspect-ratio:1;border-radius:32px;background:rgba(255,255,255,.08);border:1px solid rgba(255,255,255,.18);display:grid;place-items:center;font-size:120px;transform:rotate(-4deg)}
.usps{background:var(--soft);border-bottom:1px solid rgba(0,0,0,.05)}
.usps .wrap{display:grid;grid-template-columns:repeat(auto-fit,minmax(200px,1fr));gap:10px;padding:22px}
.usp{display:flex;align-items:center;gap:10px;font-weight:600;font-size:15px}
.usp::before{content:"✓";width:26px;height:26px;flex:none;border-radius:50%;background:var(--a);color:#fff;display:grid;place-items:center;font-size:14px}
section{padding:84px 0}
h2{font-size:clamp(28px,3.4vw,40px);letter-spacing:-.02em;margin:0 0 14px;line-height:1.15}
.lead{color:var(--muted);font-size:18px;max-width:640px;margin:0 0 40px}
.grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(250px,1fr));gap:18px}
.card{background:#fff;border:1px solid rgba(0,0,0,.08);border-radius:var(--r);padding:24px;transition:border-color .15s,transform .15s}
.card:hover{border-color:var(--a);transform:translateY(-2px)}
.card h3{margin:0 0 6px;font-size:19px;letter-spacing:-.01em}.card p{margin:0;color:var(--muted);font-size:15px}
.price{display:inline-block;margin-top:12px;font-weight:700;color:var(--a)}
.about{background:var(--soft)}
.about .wrap{display:grid;grid-template-columns:1fr 1fr;gap:56px;align-items:center}
.about p{font-size:17px;color:#383d45;margin:0 0 16px}
.about .panel{background:var(--p);color:#fff;border-radius:24px;padding:36px;min-height:300px;display:flex;flex-direction:column;justify-content:flex-end;position:relative;overflow:hidden}
.about .panel .big{position:absolute;right:-10px;top:-20px;font-size:180px;opacity:.15}
.about .panel strong{font-size:24px;line-height:1.25;display:block;margin-bottom:8px}
.gallery{display:grid;grid-template-columns:repeat(auto-fill,minmax(220px,1fr));gap:12px;margin-top:28px}.gallery img{border-radius:12px;aspect-ratio:4/3;object-fit:cover;width:100%}
.contact .wrap{display:grid;grid-template-columns:1fr 1fr;gap:40px}
.info{display:grid;gap:18px}
.info .row{display:flex;gap:14px}.info .ic{width:42px;height:42px;flex:none;border-radius:12px;background:var(--soft);display:grid;place-items:center;font-size:18px}
.info small{display:block;color:var(--muted);font-size:13px;text-transform:uppercase;letter-spacing:.08em}
.info a,.info span{font-weight:600;font-size:17px;text-decoration:none}
.hours{list-style:none;padding:0;margin:4px 0 0}.hours li{font-weight:500;font-size:16px}
form{background:#fff;border:1px solid rgba(0,0,0,.08);border-radius:20px;padding:28px;display:grid;gap:12px;box-shadow:0 20px 50px rgba(0,0,0,.06)}
label{font-size:14px;font-weight:600}
input,textarea{width:100%;padding:13px 14px;border:1px solid #d7dae0;border-radius:10px;font:inherit;font-size:16px;margin-top:5px;background:#fff}
input:focus,textarea:focus{outline:2px solid var(--a);border-color:transparent}
.hp{position:absolute;left:-5000px}
.ok{background:#e9f8ef;color:#14532d;border-radius:12px;padding:14px 16px;font-weight:600}
.map{margin-top:22px;border-radius:16px;overflow:hidden;border:1px solid rgba(0,0,0,.08)}.map iframe{width:100%;height:260px;border:0;display:block}
footer{background:#111318;color:#c9ccd3;padding:40px 0;font-size:14px}
footer .wrap{display:flex;justify-content:space-between;gap:20px;flex-wrap:wrap}
footer a{color:#fff}
.callbar{display:none}
/* Layout-varianter */
.l-bold .hero h1{text-transform:none;font-weight:900}
.l-bold .card{border-left:4px solid var(--a)}
.l-minimal .hero{background:var(--soft);color:var(--ink)}
.l-minimal .hero::before{background:radial-gradient(800px 400px at 90% 0%,color-mix(in srgb,var(--a) 22%,transparent),transparent 60%)}
.l-minimal .hero .btn-o{color:var(--ink);box-shadow:inset 0 0 0 2px rgba(0,0,0,.2)}
.l-minimal .badge{background:#fff;border-color:rgba(0,0,0,.06);box-shadow:0 30px 60px rgba(0,0,0,.08)}
.l-minimal .hero h1{font-weight:700;letter-spacing:-.03em}
.l-minimal .hero.img{color:#fff}
@media (max-width:860px){
  .nav nav{display:none}
  .hero .wrap{grid-template-columns:1fr;padding:64px 22px 72px}.badge{display:none}
  .about .wrap,.contact .wrap{grid-template-columns:1fr;gap:28px}
  section{padding:60px 0}
  .callbar{display:flex;position:fixed;bottom:0;left:0;right:0;z-index:30;gap:8px;padding:10px;background:#fff;border-top:1px solid rgba(0,0,0,.08)}
  .callbar a{flex:1;justify-content:center}
  body{padding-bottom:70px}
}
</style>
</head>
<body class="l-{{E(c.Layout)}}">
""");

        if (isDraft)
            sb.Append($"<div class=\"draft\">Forslag til ny hjemmeside for <b>{E(c.BusinessName)}</b> – lavet af {E(ctx.SellerName)}{(ctx.SellerCompany.Length > 0 ? ", " + E(ctx.SellerCompany) : "")}{(string.IsNullOrWhiteSpace(ctx.SellerPhone) ? "" : " · " + E(ctx.SellerPhone))}</div>\n");

        // Navigation
        sb.Append($"""
<header class="nav"><div class="wrap">
<a class="brand" href="#top"><span class="mark">{E(c.Icon)}</span>{E(c.BusinessName)}</a>
<nav><a href="#ydelser">{E(c.ServicesTitle.Split(' ')[0] == "Det" ? "Ydelser" : c.ServicesTitle)}</a><a href="#om">Om os</a><a href="#kontakt">Kontakt</a></nav>
{(tel != null ? $"<a class=\"btn btn-a btn-sm\" href=\"{tel}\">📞 {E(c.Phone)}</a>" : $"<a class=\"btn btn-a btn-sm\" href=\"#kontakt\">{E(c.CtaLabel)}</a>")}
</div></header>
""");

        // Hero
        var heroStyle = c.HeroImageUrl != null ? $" style=\"background-image:url('{E(c.HeroImageUrl)}')\"" : "";
        sb.Append($"""
<section class="hero{(c.HeroImageUrl != null ? " img" : "")}" id="top"{heroStyle}><div class="wrap">
<div>
<span class="eyebrow">{E(string.IsNullOrWhiteSpace(c.City) ? c.BusinessName : c.BusinessName + " · " + c.City)}</span>
<h1>{E(c.HeroTitle)}</h1>
<p>{E(c.HeroSubtitle)}</p>
<div class="ctas">
<a class="btn {(c.Layout == "minimal" && c.HeroImageUrl == null ? "btn-a" : "btn-w")}" href="#kontakt">{E(c.CtaLabel)}</a>
{(tel != null ? $"<a class=\"btn btn-o\" href=\"{tel}\">Ring {E(c.Phone)}</a>" : "")}
</div>
</div>
<div class="badge" aria-hidden="true">{E(c.Icon)}</div>
</div></section>
""");

        if (c.Usps.Count > 0)
        {
            sb.Append("<div class=\"usps\"><div class=\"wrap\">");
            foreach (var u in c.Usps) sb.Append($"<div class=\"usp\">{E(u)}</div>");
            sb.Append("</div></div>\n");
        }

        // Ydelser
        if (c.Services.Count > 0)
        {
            sb.Append($"<section id=\"ydelser\"><div class=\"wrap\"><h2>{E(c.ServicesTitle)}</h2><p class=\"lead\">{E(c.CtaLabel == "Få et tilbud" ? "Kontakt os for et uforpligtende tilbud – vi svarer hurtigt." : "Spørg os gerne, hvis du ikke kan finde det, du leder efter.")}</p><div class=\"grid\">");
            foreach (var s in c.Services)
                sb.Append($"<div class=\"card\"><h3>{E(s.Name)}</h3>{(string.IsNullOrWhiteSpace(s.Description) ? "" : $"<p>{E(s.Description)}</p>")}{(string.IsNullOrWhiteSpace(s.Price) ? "" : $"<span class=\"price\">{E(s.Price)}</span>")}</div>");
            sb.Append("</div></div></section>\n");
        }

        // Om os
        var paragraphs = (c.About ?? "").Split(new[] { "\r\n\r\n", "\n\n" }, StringSplitOptions.RemoveEmptyEntries);
        sb.Append($"<section class=\"about\" id=\"om\"><div class=\"wrap\"><div><h2>{E(c.AboutTitle)}</h2>");
        foreach (var p in paragraphs) sb.Append($"<p>{E(p.Trim())}</p>");
        sb.Append($"<a class=\"btn btn-a\" href=\"#kontakt\">{E(c.CtaLabel)}</a></div>");
        sb.Append($"<div class=\"panel\"><span class=\"big\" aria-hidden=\"true\">{E(c.Icon)}</span><strong>{E(c.Usps.FirstOrDefault() ?? c.BusinessName)}</strong><span>{E(address.Length > 0 ? address : c.City)}</span></div>");
        sb.Append("</div>");
        if (c.Gallery.Count > 0)
        {
            sb.Append("<div class=\"wrap\"><div class=\"gallery\">");
            foreach (var g in c.Gallery.Take(9)) sb.Append($"<img src=\"{E(g)}\" alt=\"{E(c.BusinessName)}\" loading=\"lazy\">");
            sb.Append("</div></div>");
        }
        sb.Append("</section>\n");

        // Kontakt
        sb.Append("<section class=\"contact\" id=\"kontakt\"><div class=\"wrap\"><div>");
        sb.Append($"<h2>Kontakt {E(c.BusinessName)}</h2><p class=\"lead\">Ring, skriv eller kig forbi. Vi glæder os til at høre fra dig.</p><div class=\"info\">");
        if (tel != null) sb.Append($"<div class=\"row\"><div class=\"ic\">📞</div><div><small>Telefon</small><a href=\"{tel}\">{E(c.Phone)}</a></div></div>");
        if (!string.IsNullOrWhiteSpace(c.Email)) sb.Append($"<div class=\"row\"><div class=\"ic\">✉</div><div><small>E-mail</small><a href=\"mailto:{E(c.Email)}\">{E(c.Email)}</a></div></div>");
        if (address.Length > 0) sb.Append($"<div class=\"row\"><div class=\"ic\">📍</div><div><small>Adresse</small>{(mapsLink != null ? $"<a href=\"{E(mapsLink)}\" target=\"_blank\" rel=\"noopener\">{E(address)}</a>" : $"<span>{E(address)}</span>")}</div></div>");
        if (c.OpeningHours.Count > 0)
        {
            sb.Append("<div class=\"row\"><div class=\"ic\">🕒</div><div><small>Åbningstider</small><ul class=\"hours\">");
            foreach (var h in c.OpeningHours) sb.Append($"<li>{E(h)}</li>");
            sb.Append("</ul></div></div>");
        }
        if (c.FacebookUrl != null || c.InstagramUrl != null)
        {
            sb.Append("<div class=\"row\"><div class=\"ic\">♥</div><div><small>Følg os</small>");
            if (c.FacebookUrl != null) sb.Append($"<a href=\"{E(c.FacebookUrl)}\" target=\"_blank\" rel=\"noopener\">Facebook</a> ");
            if (c.InstagramUrl != null) sb.Append($"<a href=\"{E(c.InstagramUrl)}\" target=\"_blank\" rel=\"noopener\">Instagram</a>");
            sb.Append("</div></div>");
        }
        sb.Append("</div>");
        if (c.Latitude.HasValue && c.Longitude.HasValue)
        {
            var lat = c.Latitude.Value; var lon = c.Longitude.Value;
            var inv = CultureInfo.InvariantCulture;
            var bbox = string.Format(inv, "{0},{1},{2},{3}", lon - 0.008, lat - 0.004, lon + 0.008, lat + 0.004);
            sb.Append(string.Format(inv, "<div class=\"map\"><iframe loading=\"lazy\" title=\"Kort\" src=\"https://www.openstreetmap.org/export/embed.html?bbox={0}&amp;layer=mapnik&amp;marker={1},{2}\"></iframe></div>", bbox, lat, lon));
        }
        sb.Append("</div>");

        if (c.ShowContactForm)
        {
            if (ctx.FormSent)
                sb.Append("<div><div class=\"ok\">Tak for din besked! Vi vender tilbage hurtigst muligt.</div></div>");
            else
                sb.Append($"""
<form method="post" action="{E(formPath)}">
<h3 style="margin:0 0 4px;font-size:22px">Skriv til os</h3>
<label>Navn<input name="name" required maxlength="200" autocomplete="name"></label>
<label>Telefon<input name="phone" type="tel" maxlength="40" autocomplete="tel"></label>
<label>E-mail<input name="email" type="email" maxlength="200" autocomplete="email"></label>
<label>Besked<textarea name="message" rows="4" required maxlength="4000"></textarea></label>
<label class="hp">Lad være tom<input name="website" tabindex="-1" autocomplete="off"></label>
<button class="btn btn-a" type="submit">Send besked</button>
<small style="color:var(--muted)">Vi bruger kun dine oplysninger til at besvare din henvendelse.</small>
</form>
""");
        }
        sb.Append("</div></section>\n");

        // Footer
        sb.Append($"""
<footer><div class="wrap">
<div><strong style="color:#fff">{E(c.BusinessName)}</strong><br>{E(address)}{(c.Cvr != null ? " · CVR " + E(c.Cvr) : "")}</div>
<div>{(tel != null ? $"<a href=\"{tel}\">{E(c.Phone)}</a>" : "")}{(c.Email != null ? $" · <a href=\"mailto:{E(c.Email)}\">{E(c.Email)}</a>" : "")}</div>
</div></footer>
""");

        sb.Append("<div class=\"callbar\">");
        if (tel != null) sb.Append($"<a class=\"btn btn-a\" href=\"{tel}\">📞 Ring</a>");
        sb.Append($"<a class=\"btn btn-w\" style=\"box-shadow:inset 0 0 0 2px #e5e7eb\" href=\"#kontakt\">{E(c.CtaLabel)}</a></div>\n");
        sb.Append("</body></html>");
        return sb.ToString();
    }

    private static string SafeColor(string? c, string fallback)
        => c != null && System.Text.RegularExpressions.Regex.IsMatch(c, "^#[0-9a-fA-F]{3,8}$") ? c : fallback;

    public static string NotFound() => """
<!doctype html><html lang="da"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Siden findes ikke</title>
<style>body{font-family:system-ui,sans-serif;display:grid;place-items:center;min-height:100vh;margin:0;background:#f5f5f2;color:#222}div{text-align:center}</style></head>
<body><div><h1>Siden findes ikke</h1><p>Linket er måske udløbet eller siden er sat på pause.</p></div></body></html>
""";
}
