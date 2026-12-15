using System.Data.Common;

using GenHTTP.Lambda.Data;

using EvolveDb.Migration;

using Microsoft.Data.Sqlite;

namespace GenHTTP.Lambda.Tests.Infrastructure;

/// <summary>
/// Records as a release before left them: a store migrated only as far as a
/// version of its own, and rows written into it as that release wrote them -
/// for a test that starts the platform on them.
/// </summary>
internal static class EarlierRecords
{

    /// <summary>
    /// A data directory of a test's own.
    /// </summary>
    public static string NewDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "genhttp-lambda-tests", Guid.NewGuid().ToString("n"));

        Directory.CreateDirectory(directory);

        return directory;
    }

    /// <summary>
    /// Opens a SQLite file, without a pool to keep it open after.
    /// </summary>
    public static Func<ValueTask<DbConnection>> Sqlite(string file) => async () =>
    {
        var connection = new SqliteConnection($"Data Source={file};Pooling=false");

        await connection.OpenAsync();

        return connection;
    };

    /// <summary>
    /// Migrates a store as far as the given version - all the way without
    /// one - and writes the rows given into it.
    /// </summary>
    /// <param name="location">Where the migrations of the store are, as the namespace of the resources</param>
    public static async Task SeedAsync(Func<ValueTask<DbConnection>> open, string location, string? version, string rows)
    {
        await using var connection = await open();

        var evolve = new EvolveDb.Evolve(connection, _ => { })
        {
            Locations = [],
            EmbeddedResourceAssemblies = [typeof(LambdaDbContext).Assembly],
            EmbeddedResourceFilters = [location],
            IsEraseDisabled = true,
            MetadataTableName = "schema_versions"
        };

        if (version != null)
        {
            evolve.TargetVersion = new MigrationVersion(version);
        }

        evolve.Migrate();

        await using var command = connection.CreateCommand();

        command.CommandText = rows;

        await command.ExecuteNonQueryAsync();
    }

}
