using Microsoft.EntityFrameworkCore;
using Rabbent.Api.Services;

namespace Rabbent.Api.Data;

/// <summary>Prepares the database when the API starts.</summary>
public static class DatabaseStartup
{
    /// <summary>
    /// A new, empty database is created automatically. A database that already holds tables is only upgraded when
    /// Database:MigrateOnStartup is true, so real data is never migrated before someone has taken a backup.
    /// </summary>
    public static async Task PrepareAsync(IServiceProvider services, IConfiguration configuration, IWebHostEnvironment environment, ILogger logger)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
        if (pending.Count > 0)
        {
            var isExisting = (await db.Database.GetAppliedMigrationsAsync()).Any() || await HasTablesAsync(db);
            if (isExisting && !configuration.GetValue("Database:MigrateOnStartup", false))
            {
                throw new InvalidOperationException(
                    $"Database '{db.Database.GetDbConnection().Database}' needs {pending.Count} migration(s): {string.Join(", ", pending)}. " +
                    "Nothing was changed. Back it up, then apply them as described in DEPLOYMENT_GUIDE.md " +
                    "(or set Database__MigrateOnStartup=true for one start).");
            }

            logger.LogInformation("Applying {Count} database migration(s).", pending.Count);
            await db.Database.MigrateAsync();
        }

        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasherService>();
        // Sample products, coupons and delivery prices are for development; a live store starts empty.
        var includeSampleData = configuration.GetValue("Seed:SampleData", !environment.IsProduction());
        await DbSeeder.SeedAsync(db, hasher, configuration, includeSampleData);
    }

    private static async Task<bool> HasTablesAsync(AppDbContext db) =>
        await db.Database.CanConnectAsync()
        && await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM sys.tables WHERE is_ms_shipped = 0").SingleAsync() > 0;
}
