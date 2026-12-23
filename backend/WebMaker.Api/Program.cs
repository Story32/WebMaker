using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WebMaker.Api;
using WebMaker.Api.Data;
using WebMaker.Api.Endpoints;
using WebMaker.Api.Services;
using WebMaker.Api.Services.Commands;
using WebMaker.Api.Services.Financials;
using WebMaker.Api.Services.Geocoding;
using WebMaker.Api.Services.Import;
using WebMaker.Api.Services.Pricing;
using WebMaker.Api.Services.Sites;
using WebMaker.Api.Services.Sources;
using WebMaker.Api.Services.WebsiteCheck;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

builder.Services.Configure<WebMakerOptions>(config.GetSection("WebMaker"));

// Database: SQL Server (standard) eller SQLite (hurtig lokal test)
var provider = config["Database:Provider"] ?? "SqlServer";
builder.Services.AddDbContext<AppDbContext>(o =>
{
    if (provider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase))
        o.UseSqlite(config.GetConnectionString("Sqlite") ?? "Data Source=webmaker.db");
    else
        o.UseSqlServer(config.GetConnectionString("DefaultConnection"), sql => sql.EnableRetryOnFailure());
});

builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    o.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
});

// HTTP-klienter til datakilder
builder.Services.AddHttpClient<CvrClient>();
builder.Services.AddHttpClient<CvrApiDkClient>();
builder.Services.AddHttpClient<OverpassClient>();
builder.Services.AddHttpClient<FinancialsClient>();
builder.Services.AddHttpClient<AiCopywriter>();
builder.Services.AddHttpClient<Geocoder>();

// Hjemmesidetjek / kvalificering af leads
builder.Services.AddHttpClient(DohResolver.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(6));
builder.Services.AddSingleton<IDnsResolver, DohResolver>();
builder.Services.AddHttpClient<IPageFetcher, PageFetcher>()
    .ConfigurePrimaryHttpMessageHandler(sp => new SocketsHttpHandler
    {
        // Viderestillinger følges manuelt, så kæden kan dokumenteres
        AllowAutoRedirect = false,
        ConnectTimeout = TimeSpan.FromSeconds(6),
        AutomaticDecompression = System.Net.DecompressionMethods.All,
        // Navneopslag via DNS-over-HTTPS i stedet for internetudbyderens DNS
        ConnectCallback = PageFetcher.ConnectViaDoh(sp.GetRequiredService<IDnsResolver>()),
        // Små virksomheders sider: accepter udløbne/forkerte certifikater (vi læser kun indholdet)
        SslOptions = { RemoteCertificateValidationCallback = (_, _, _, _) => true }
    });
builder.Services.AddSingleton<IUsageBudget, DbUsageBudget>();
builder.Services.AddHttpClient<IWebSearchClient, BraveSearchClient>();
builder.Services.AddTransient<IGeoLocator, GeocoderLocator>();
builder.Services.AddTransient<ICvrLookup, CvrApiLookup>();
builder.Services.AddTransient<CvrMatcher>();
builder.Services.AddSingleton<LeadExclusion>();
builder.Services.AddTransient<WebsiteChecker>();

builder.Services.AddSingleton(sp => new PriceEstimator(sp.GetRequiredService<IOptions<WebMakerOptions>>()));
builder.Services.AddScoped<BusinessService>();
builder.Services.AddScoped<SiteBuilder>();
builder.Services.AddScoped<SiteService>();
builder.Services.AddScoped<CommandService>();
builder.Services.AddSingleton<ImportQueue>();
builder.Services.AddSingleton<ImportProgress>();
builder.Services.AddHostedService<ImportWorker>();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = "webmaker.auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.SlidingExpiration = true;
        o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
        o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
    });
builder.Services.AddAuthorization();

var app = builder.Build();

// Opret/migrér database ved opstart
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    DatabaseInitializer.Initialize(db, app.Logger);

    // Udfyld region på virksomheder der mangler den (fx data fra før regionsfilteret)
    var missing = db.Businesses.Where(b => b.Region == null && (b.PostalCode != null || b.Municipality != null)).Take(50_000).ToList();
    foreach (var b in missing) b.Region = WebMaker.Api.Services.Regions.RegionCatalog.Resolve(b.Municipality, b.PostalCode);
    if (missing.Count > 0) db.SaveChanges();

    // Frasorteringsreglerne er konfigurerbare: anvend de aktuelle regler på alle virksomheder ved opstart
    var exclusion = scope.ServiceProvider.GetRequiredService<LeadExclusion>();
    var svc = scope.ServiceProvider.GetRequiredService<BusinessService>();
    var candidates = db.Businesses.Select(b => new { b.Id, b.Name, b.IndustryCode, b.IndustryText, b.CompanyForm, b.ManualInclude, b.ExcludedReason }).ToList();
    var changedIds = candidates
        .Where(c => (c.ManualInclude ? null : exclusion.Evaluate(c.Name, c.IndustryCode, c.IndustryText, c.CompanyForm)) != c.ExcludedReason)
        .Select(c => c.Id).ToList();
    foreach (var chunk in changedIds.Chunk(500))
    {
        foreach (var b in db.Businesses.Where(b => chunk.Contains(b.Id)).ToList()) svc.Recompute(b);
        db.SaveChanges();
    }
    if (changedIds.Count > 0) app.Logger.LogInformation("Frasorteringsregler opdateret for {Count} virksomheder", changedIds.Count);
}

var opts = app.Services.GetRequiredService<IOptions<WebMakerOptions>>().Value;
UrlClassifier.Configure(opts.Verification.ExtraDirectoryHosts);
if (string.IsNullOrWhiteSpace(config[BraveSearchClient.ApiKeyVariable]))
    app.Logger.LogWarning("{Var} er ikke sat – hjemmesidetjekket kører uden websøgning, og leads markeres som 'Usikker' i stedet for 'Ingen hjemmeside fundet'.",BraveSearchClient.ApiKeyVariable);
if (string.IsNullOrWhiteSpace(opts.AdminPassword))
{
    if (app.Environment.IsProduction())
        throw new InvalidOperationException("Sæt WebMaker:AdminPassword (fx som miljøvariabel WebMaker__AdminPassword) før du kører i produktion.");
    app.Logger.LogWarning("WebMaker:AdminPassword er ikke sat – login er ikke muligt.");
}

app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedHost
});
app.UseAuthentication();
app.UseAuthorization();
app.UseCustomDomainSites();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapAuthEndpoints();
var api = app.MapGroup("/api").RequireAuthorization();
api.MapBusinessEndpoints();
api.MapSiteAdminEndpoints();
api.MapMiscEndpoints();
app.MapPublicSiteEndpoints();
app.MapGet("/healthz", () => Results.Ok("ok")).AllowAnonymous();

// React-appen (bygget til wwwroot) – alt der ikke er /api eller /s/
app.MapFallbackToFile("index.html").AllowAnonymous();

app.Run();

public partial class Program { }
