using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace WebMaker.Api.Data;

/// <summary>Opretter eller opdaterer databasen ved opstart.</summary>
public static class DatabaseInitializer
{
    public static void Initialize(AppDbContext db, ILogger log)
    {
        if (!db.Database.IsSqlServer())
        {
            // SQLite er kun til hurtig lokal test. Migrationerne er lavet til SQL Server,
            // så her oprettes tabellerne direkte. Slet test-databasefilen, når modellen ændres.
            db.Database.EnsureCreated();
            return;
        }

        BaselineDatabaseCreatedWithoutMigrations(db, log);
        db.Database.Migrate();
    }

    /// <summary>
    /// Tidligere versioner oprettede databasen med EnsureCreated, uden migrationshistorik.
    /// Migrate() ville så forsøge at oprette tabellerne igen og fejle. Findes tabellerne allerede,
    /// men ingen historik, markeres den første migration (Initial) som kørt, så kun de nyere køres.
    /// </summary>
    private static void BaselineDatabaseCreatedWithoutMigrations(AppDbContext db, ILogger log)
    {
        if (!db.Database.CanConnect()) return;                    // Databasen findes ikke endnu: Migrate opretter alt
        if (db.Database.GetAppliedMigrations().Any()) return;     // Styres allerede af migrationer

        var tablesExist = db.Database
            .SqlQueryRaw<int>("SELECT CASE WHEN OBJECT_ID(N'dbo.Businesses', N'U') IS NULL THEN 0 ELSE 1 END AS Value")
            .AsEnumerable().First() == 1;
        if (!tablesExist) return;

        var initial = db.Database.GetMigrations().First();
        var history = db.GetService<IHistoryRepository>();
        db.Database.ExecuteSqlRaw(history.GetCreateIfNotExistsScript());
        db.Database.ExecuteSqlRaw(history.GetInsertScript(new HistoryRow(initial, ProductInfo.GetVersion())));
        log.LogWarning("Databasen var oprettet uden migrationer. Markerede {Migration} som kørt og opdaterer nu med de nyere migrationer.", initial);
    }
}
