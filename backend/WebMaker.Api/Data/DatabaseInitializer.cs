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

        var all = db.Database.GetMigrations().ToList();
        var baseline = new List<string> { all.First() };
        // Senere migrationer, hvis ændringer en ældre EnsureCreated-version kan have lavet i forvejen
        foreach (var (suffix, table, column) in AlreadyCreatedBy)
        {
            var id = all.FirstOrDefault(m => m.EndsWith("_" + suffix));
            if (id != null && ColumnExists(db, table, column)) baseline.Add(id);
        }

        var history = db.GetService<IHistoryRepository>();
        db.Database.ExecuteSqlRaw(history.GetCreateIfNotExistsScript());
        foreach (var id in baseline)
            db.Database.ExecuteSqlRaw(history.GetInsertScript(new HistoryRow(id, ProductInfo.GetVersion())));
        log.LogWarning("Databasen var oprettet uden migrationer. Markerede {Migrations} som kørt og opdaterer nu med de øvrige migrationer.", string.Join(", ", baseline));
    }

    /// <summary>Migration → kolonne, der viser at ændringen allerede findes (fx Region fra versionen med regionsfiltre).</summary>
    private static readonly (string Suffix, string Table, string Column)[] AlreadyCreatedBy =
    {
        ("AddGeocoding", "Businesses", "GeocodedAt"),
        ("AddRegion", "Businesses", "Region"),
    };

    private static bool ColumnExists(AppDbContext db, string table, string column) =>
        db.Database.SqlQueryRaw<int>(
            "SELECT CASE WHEN COL_LENGTH({0}, {1}) IS NULL THEN 0 ELSE 1 END AS Value", $"dbo.{table}", column)
            .AsEnumerable().First() == 1;
}
