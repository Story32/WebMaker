using Microsoft.EntityFrameworkCore;

namespace WebMaker.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Business> Businesses => Set<Business>();
    public DbSet<FinancialReport> FinancialReports => Set<FinancialReport>();
    public DbSet<Activity> Activities => Set<Activity>();
    public DbSet<Site> Sites => Set<Site>();
    public DbSet<ContactSubmission> ContactSubmissions => Set<ContactSubmission>();
    public DbSet<Deal> Deals => Set<Deal>();
    public DbSet<ImportJob> ImportJobs => Set<ImportJob>();
    public DbSet<WebsiteCheckRun> WebsiteCheckRuns => Set<WebsiteCheckRun>();
    public DbSet<ApiUsage> ApiUsages => Set<ApiUsage>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Business>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(300).IsRequired();
            e.Property(x => x.Cvr).HasMaxLength(8);
            e.Property(x => x.PNumber).HasMaxLength(10);
            e.Property(x => x.CompanyForm).HasMaxLength(100);
            e.Property(x => x.IndustryCode).HasMaxLength(10);
            e.Property(x => x.IndustryText).HasMaxLength(300);
            e.Property(x => x.Category).HasMaxLength(50);
            e.Property(x => x.Street).HasMaxLength(300);
            e.Property(x => x.PostalCode).HasMaxLength(10);
            e.Property(x => x.City).HasMaxLength(100);
            e.Property(x => x.Municipality).HasMaxLength(100);
            e.Property(x => x.GeocodeNote).HasMaxLength(30);
            e.Property(x => x.Region).HasMaxLength(30);
            e.Property(x => x.Phone).HasMaxLength(40);
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.Website).HasMaxLength(400);
            e.Property(x => x.FacebookUrl).HasMaxLength(400);
            e.Property(x => x.InstagramUrl).HasMaxLength(400);
            e.Property(x => x.OpeningHours).HasMaxLength(500);
            e.Property(x => x.WebsiteCheckNote).HasMaxLength(500);
            e.Property(x => x.ExcludedReason).HasMaxLength(200);
            e.Property(x => x.EmployeesInterval).HasMaxLength(30);
            e.Property(x => x.ContactPerson).HasMaxLength(200);
            e.Property(x => x.Source).HasMaxLength(30);
            e.Property(x => x.SourceId).HasMaxLength(100);
            e.Property(x => x.WebsiteStatus).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.PipelineStatus).HasConversion<string>().HasMaxLength(20);
            foreach (var p in new[] { nameof(Business.GrossProfit), nameof(Business.Revenue), nameof(Business.NetProfit), nameof(Business.Equity), nameof(Business.SuggestedSetupPrice), nameof(Business.SuggestedMonthlyPrice) })
                e.Property(p).HasPrecision(18, 2);

            e.HasIndex(x => x.Cvr);
            e.HasIndex(x => x.PNumber);
            e.HasIndex(x => new { x.Source, x.SourceId });
            e.HasIndex(x => x.WebsiteStatus);
            e.HasIndex(x => x.PipelineStatus);
            e.HasIndex(x => x.Category);
            e.HasIndex(x => x.PostalCode);
            e.HasIndex(x => x.Region);
            e.HasIndex(x => x.City);
            e.HasIndex(x => x.LeadScore);
            e.HasIndex(x => x.Name);
        });

        b.Entity<FinancialReport>(e =>
        {
            e.HasOne(x => x.Business).WithMany(x => x.FinancialReports).HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
            foreach (var p in new[] { nameof(FinancialReport.Revenue), nameof(FinancialReport.GrossProfit), nameof(FinancialReport.NetProfit), nameof(FinancialReport.Equity) })
                e.Property(p).HasPrecision(18, 2);
            e.Property(x => x.SourceUrl).HasMaxLength(600);
            e.HasIndex(x => new { x.BusinessId, x.Year });
        });

        b.Entity<Activity>(e =>
        {
            e.HasOne(x => x.Business).WithMany(x => x.Activities).HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Text).HasMaxLength(4000);
            e.HasIndex(x => x.CreatedAt);
        });

        b.Entity<Site>(e =>
        {
            e.HasOne(x => x.Business).WithMany(x => x.Sites).HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Slug).HasMaxLength(120).IsRequired();
            e.HasIndex(x => x.Slug).IsUnique();
            e.Property(x => x.Template).HasMaxLength(50);
            e.Property(x => x.Theme).HasMaxLength(50);
            e.Property(x => x.CustomDomain).HasMaxLength(200);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        });

        b.Entity<ContactSubmission>(e =>
        {
            e.HasOne(x => x.Site).WithMany(x => x.Submissions).HasForeignKey(x => x.SiteId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.Phone).HasMaxLength(40);
            e.Property(x => x.Message).HasMaxLength(4000);
        });

        b.Entity<Deal>(e =>
        {
            e.HasOne(x => x.Business).WithMany(x => x.Deals).HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.SetupPrice).HasPrecision(18, 2);
            e.Property(x => x.MonthlyPrice).HasPrecision(18, 2);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Notes).HasMaxLength(2000);
        });

        b.Entity<ImportJob>(e =>
        {
            e.Property(x => x.Source).HasMaxLength(30);
            e.Property(x => x.Query).HasMaxLength(1000);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.Error).HasMaxLength(2000);
        });

        b.Entity<WebsiteCheckRun>(e =>
        {
            e.HasOne(x => x.Business).WithMany().HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Url).HasMaxLength(400);
            e.Property(x => x.Reason).HasMaxLength(1000);
            e.Property(x => x.WebSearch).HasMaxLength(20);
            e.HasIndex(x => new { x.BusinessId, x.CheckedAt });
        });

        b.Entity<ApiUsage>(e =>
        {
            e.Property(x => x.Provider).HasMaxLength(30);
            e.Property(x => x.Period).HasMaxLength(10);
            e.HasIndex(x => new { x.Provider, x.Period }).IsUnique();
        });
    }
}
