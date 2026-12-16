using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Api.Databases;
using GenHTTP.Lambda.Capabilities;
using GenHTTP.Lambda.Infrastructure;
using GenHTTP.Lambda.Services.Databases;
using GenHTTP.Lambda.Services.Deployment;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// The database of a lambda: where it keeps its records, reached with
/// <c>Database.GetConnectionAsync()</c>.
/// </summary>
/// <remarks>
/// What keeps it is the database integration (SQLite, PostgreSQL); the code
/// names none of them, and is compiled against the connection type of the
/// one there is. The client library of that integration is what the lambda is
/// handed once it may use a database, so code written against SQLite before
/// keeps compiling where SQLite keeps it.
/// </remarks>
public sealed class DatabaseCapability(IDatabaseVault vault, IDatabaseProvider provider) : IStatefulCapability
{
    private CapabilityCompilation? _compilation;

    #region Description

    public string Id => CapabilityIds.Database;

    public CapabilityInfo Info { get; } = new(
        "Database",
        "A database of the lambda's own for its records, reached with Database.GetConnectionAsync() and kept by the installation.",
        "Records",
        "Your app keeps its records - entries, orders, accounts - which you can look at and correct.",
        BuiltIn: true,
        Defaults: BuiltInRules.Everywhere
    );

    public CapabilityCompilation Compilation => _compilation ??= Compile();

    /// <remarks>
    /// The client library of the database is the capability's, whole: a
    /// lambda names its connection, its exceptions and its types, and the
    /// code guard keeps it on the connection it is handed - one it opens
    /// itself is refused (<c>DatabaseGuard</c>).
    /// </remarks>
    private CapabilityCompilation Compile()
    {
        var assemblies = BuiltInAssemblies.Load(provider.Binding.Assemblies).ToList();

        return new(assemblies,
                   provider.Binding.Namespaces,
                   new CapabilitySurface(assemblies, [], [], CapabilityClaim.Nothing, []),
                   new CapabilityBinding("Database", typeof(ILambdaDatabase<>).MakeGenericType(provider.Binding.Connection)));
    }

    public CapabilityExport Export => BuiltInExports.Database;

    public bool EnabledByDefault => false;

    public string Guide(CapabilityGuideContext context) => $$"""
        The lambda's own, for its records. enable_capability 'database' makes it empty; switching it on or off restarts the lambda on its next request; while off, Database.GetConnectionAsync() throws. demo-crud shows it all: {{context.Entry}} migrates, Store.cs maps and queries, resources/migrations/ holds the schema. Name no database: the code runs on any.

        The schema is Evolve migrations in resources/migrations/ (V1__Create_tasks.sql, V2__Add_due_date.sql), applied at the top of {{context.Entry}} before anything is served:

        ```csharp
        await using (var connection = await Database.GetConnectionAsync())
        {
            new Evolve(connection) { Locations = [Resources.Root + "migrations"], IsEraseDisabled = true }.Migrate();
        }
        ```

        - Never change an applied migration - Evolve refuses to start; a schema change is the next file. A preview migrates its feature's copy first.
        - A rollback runs older code on a newer schema: prefer additive changes - new tables, columns with a default - over dropping or renaming what an older version reads.
        - Plain SQL: TEXT, INTEGER, BIGINT, BOOLEAN, DOUBLE PRECISION; keys you make (Guid text), no AUTOINCREMENT or SERIAL; unquoted names.

        Records go through Entity Framework Core: a DbContext of yours mapping those tables on the connection handed in - class Records(DbConnection connection) : DbContext, options.UseDatabase(connection) in OnConfiguring, await using var db = new Records(await Database.GetConnectionAsync()) per request, never in a shared field.

        - Awaited: ToListAsync, FindAsync, SaveChangesAsync, ExecuteUpdateAsync.
        - Inside a DbContext, Database is the context's own: hand the connection in.
        - EnsureCreated, Migrate and EF's migrations are refused: a new property needs a migration first.
        - ExecuteUpdateAsync(s => s.SetProperty(v => v.Votes, v => v.Votes + 1)) counts every request without a lock; add a row that may not exist inside db.Database.BeginTransactionAsync().
        - A taken unique value fails SaveChangesAsync with a DbUpdateException: if the row is there now, answer 409 (demo-registration). Times as ISO 8601 UTC text through a converter (demo-crud).
        - Of EF's namespaces only the root, Metadata.Builders, ChangeTracking and Storage.ValueConversion; a connection of your own is refused.{{BuiltInGuides.Added(provider, context)}}
        """;

    #endregion

    #region Binding

    public object? Bind(DataScope scope) => vault.Bind(scope.LambdaId, scope.FeatureId);

    #endregion

    #region Data

    public ValueTask ActivateAsync(DataScope scope, CancellationToken cancellation = default) => vault.CreateAsync(scope.LambdaId, cancellation);

    public ValueTask DeactivateAsync(long lambdaId, CancellationToken cancellation = default) => vault.ClearAsync(lambdaId, cancellation);

    public ValueTask CopyAsync(DataScope source, DataScope target, CancellationToken cancellation = default)
        => vault.CopyAsync(source.LambdaId, BuiltInScopes.CopyTarget(source, target), cancellation);

    public ValueTask DeleteScopeAsync(DataScope scope, CancellationToken cancellation = default)
        => vault.RemoveCopyAsync(scope.LambdaId, BuiltInScopes.Copy(scope), cancellation);

    public ValueTask DeleteAllAsync(long lambdaId, CancellationToken cancellation = default) => vault.ClearAsync(lambdaId, cancellation);

    /// <remarks>
    /// What it holds is counted in tables - Evolve's history of the
    /// migrations among them, since the app made it - and its size as the
    /// database takes it; its room is what the workspace leaves of the
    /// lambda's.
    /// </remarks>
    public async ValueTask<CapabilityUsage> UsageAsync(DataScope scope, CancellationToken cancellation = default)
    {
        var room = await vault.RoomOfAsync(scope.LambdaId, scope.FeatureId, cancellation);

        await using var connection = await vault.OpenForReadingAsync(scope.LambdaId, scope.FeatureId, cancellation);

        if (connection == null)
        {
            return new CapabilityUsage(0, 0, room);
        }

        var tables = (await provider.TablesAsync(connection, cancellation)).Count(t => !t.View);

        return new CapabilityUsage(await vault.SizeOfAsync(scope.LambdaId, scope.FeatureId, cancellation), tables, room);
    }

    #endregion

}
