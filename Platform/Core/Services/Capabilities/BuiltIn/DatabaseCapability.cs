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

    public CapabilityCompilation Compilation => _compilation ??= new(
        [.. BuiltInAssemblies.Load(provider.Binding.Assemblies)],
        provider.Binding.Namespaces,
        new CapabilityBinding("Database", typeof(ILambdaDatabase<>).MakeGenericType(provider.Binding.Connection))
    );

    public CapabilityExport Export => BuiltInExports.Database;

    public bool EnabledByDefault => false;

    public string Guide(CapabilityGuideContext context)
        => "The lambda's own database, for its records: `await Database.GetConnectionAsync()` opens a connection to it, which Entity Framework Core "
         + "is configured on with `options.UseDatabase(connection)`. Its schema is migrated with Evolve from resources/migrations/. "
         + "Switched on with enable_capability; see platform_guide, database, and the demo demo-crud.";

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
    /// database takes it.
    /// </remarks>
    public async ValueTask<CapabilityUsage> UsageAsync(DataScope scope, CancellationToken cancellation = default)
    {
        await using var connection = await vault.OpenForReadingAsync(scope.LambdaId, scope.FeatureId, cancellation);

        if (connection == null)
        {
            return new CapabilityUsage(0, 0);
        }

        var tables = (await provider.TablesAsync(connection, cancellation)).Count(t => !t.View);

        return new CapabilityUsage(await vault.SizeOfAsync(scope.LambdaId, scope.FeatureId, cancellation), tables);
    }

    #endregion

}
