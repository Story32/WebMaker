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
builder.Services.AddHttpClient<WebsiteChecker>()
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 5,
        ConnectTimeout = TimeSpan.FromSeconds(5),
        // Tjek af små virksomheders sider: accepter udløbne/forkerte certifikater (vi læser kun forsiden)
        SslOptions = { RemoteCertificateValidationCallback = (_, _, _, _) => true }
    });

builder.Services.AddSingleton(sp => new PriceEstimator(sp.GetRequiredService<IOptions<WebMakerOptions>>()));
builder.Services.AddScoped<BusinessService>();
builder.Services.AddScoped<SiteBuilder>();
builder.Services.AddScoped<SiteService>();
builder.Services.AddScoped<CommandService>();
builder.Services.AddSingleton<ImportQueue>();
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
    if (db.Database.IsSqlServer() && db.Database.GetMigrations().Any())
        db.Database.Migrate();
    else
        db.Database.EnsureCreated();

    // Udfyld region på virksomheder der mangler den (fx data fra før regionsfilteret)
    var missing = db.Businesses.Where(b => b.Region == null && (b.PostalCode != null || b.Municipality != null)).Take(50_000).ToList();
    foreach (var b in missing) b.Region = WebMaker.Api.Services.Regions.RegionCatalog.Resolve(b.Municipality, b.PostalCode);
    if (missing.Count > 0) db.SaveChanges();
}

var opts = app.Services.GetRequiredService<IOptions<WebMakerOptions>>().Value;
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
