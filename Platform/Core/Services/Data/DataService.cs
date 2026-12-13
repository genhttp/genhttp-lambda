using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Data;
using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Api.Databases;
using GenHTTP.Lambda.Services.Databases;
using GenHTTP.Lambda.Services.Deployment;
using GenHTTP.Lambda.Services.Features;
using GenHTTP.Lambda.Services.Meta;
using GenHTTP.Lambda.Services.Secrets;
using GenHTTP.Lambda.Services.Workspace;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Services.Data;

/// <summary>
/// Keeps which capabilities keeping data each lambda has switched on, and
/// measures what they hold.
/// </summary>
/// <remarks>
/// The platform's own - the database, the workspace, the secrets - are
/// measured against what the lambda's tier gives them; a capability of the
/// host's says what it keeps itself, while it is on.
/// </remarks>
public sealed class DataService(IDbContextFactory<LambdaDbContext> databases, ILambdaLookup meta, IWorkspaceService workspace,
                                IFeatureService features, ISecretVault secrets, IDatabaseVault stores, IDatabaseProvider provider, IDeploymentService deployments,
                                ICapabilityCatalog capabilities, ILogger<DataService> logger) : IDataService
{

    #region Functionality

    public async ValueTask<IReadOnlyList<DataStoreInfo>> ListAsync(string privateKey, string? feature = null, CancellationToken cancellation = default)
    {
        var id = await RequireIdAsync(privateKey, cancellation);

        long? featureId = feature != null ? (await features.RequireAsync(privateKey, feature, false, cancellation)).FeatureId : null;

        var kept = capabilities.Installed.OfType<IStatefulCapability>().ToList();

        var switches = await ReadAsync(id, kept, cancellation);

        var stores = new List<DataStoreInfo>();

        foreach (var capability in kept)
        {
            stores.Add(await DescribeAsync(id, capability, switches[capability.Id], featureId, cancellation));
        }

        return stores;
    }

    public async ValueTask<IReadOnlyDictionary<string, bool>> SwitchedOnAsync(long lambdaId, CancellationToken cancellation = default)
        => (await ReadAsync(lambdaId, [.. capabilities.Installed.OfType<IStatefulCapability>()], cancellation)).ToDictionary(s => s.Key, s => s.Value.Enabled);

    public async ValueTask<DataStoreInfo> GetAsync(string privateKey, string kind, CancellationToken cancellation = default)
    {
        var wanted = Stateful(kind);

        var id = await RequireIdAsync(privateKey, cancellation);

        return await DescribeAsync(id, wanted, (await ReadAsync(id, [wanted], cancellation))[wanted.Id], null, cancellation);
    }

    public async ValueTask<bool> SwitchAsync(long lambdaId, IStatefulCapability capability, bool on, CancellationToken cancellation = default)
    {
        if ((await ReadAsync(lambdaId, [capability], cancellation))[capability.Id].Enabled == on)
        {
            return false;
        }

        if (on)
        {
            // there before it is switched on, so the first request finds it
            await capability.ActivateAsync(new DataScope(lambdaId), cancellation);

            // and switched on once it is there, whoever cancels
            await RecordAsync(lambdaId, capability.Id, true);

            logger.LogInformation("Enabled capability {Capability} of lambda #{LambdaId}", capability.Id, lambdaId);
        }
        else
        {
            // switched off first, so nothing new arrives while the rest goes -
            // and the rest goes whoever cancels, or it would stay behind unseen
            await RecordAsync(lambdaId, capability.Id, false);

            // with the copies of the features: a copy is still the data,
            // and switching it off leaves none of it
            await capability.DeactivateAsync(lambdaId, CancellationToken.None);

            logger.LogInformation("Disabled and deleted capability {Capability} of lambda #{LambdaId}", capability.Id, lambdaId);
        }

        return true;
    }

    #endregion

    #region Measuring

    /// <summary>
    /// What a capability keeping data holds, in the figures every one can give.
    /// </summary>
    /// <param name="featureId">The feature whose copy is meant, or nothing for the lambda's own</param>
    private async ValueTask<DataStoreInfo> DescribeAsync(long lambdaId, IStatefulCapability capability, DataSwitch state, long? featureId, CancellationToken cancellation)
    {
        var id = capability.Id;

        switch (id)
        {
            case DataKinds.WorkspaceId:
                {
                    var listing = await workspace.ListAsync(lambdaId, featureId, cancellation);

                    return new DataStoreInfo(id, state.Enabled, capability.EnabledByDefault, state.Changed, listing.Files.Count, listing.UsedBytes, listing.QuotaBytes);
                }
            case DataKinds.SecretsId:
                {
                    var count = await secrets.CountAsync(lambdaId, featureId, cancellation);

                    return new DataStoreInfo(id, state.Enabled, capability.EnabledByDefault, state.Changed, count, 0, 0, SecretVault.MaxSecrets);
                }
            case DataKinds.DatabaseId:
                {
                    var room = await stores.RoomOfAsync(lambdaId, featureId, cancellation);

                    if (!state.Enabled)
                    {
                        return new DataStoreInfo(id, false, capability.EnabledByDefault, state.Changed, 0, 0, room);
                    }

                    // what it holds is counted in tables, and its room as the
                    // database takes it
                    var tables = await CountTablesAsync(lambdaId, featureId, cancellation);

                    return new DataStoreInfo(id, true, capability.EnabledByDefault, state.Changed, tables, await stores.SizeOfAsync(lambdaId, featureId, cancellation), room);
                }
            default:
                {
                    var usage = state.Enabled ? await UsageOfAsync(capability, new DataScope(lambdaId, featureId), cancellation) : null;

                    return new DataStoreInfo(id, state.Enabled, capability.EnabledByDefault, state.Changed, (int)Math.Min(usage?.Items ?? 0, int.MaxValue),
                                             usage?.Used ?? 0, 0);
                }
        }
    }

    /// <summary>
    /// What a capability of the host's says it keeps, or nothing where it
    /// cannot say.
    /// </summary>
    /// <remarks>
    /// Asked as the data of a lambda is listed - which is what its owner and
    /// an agent read before anything else - so a capability that fails to
    /// count is logged and passed over rather than failing what they read.
    /// </remarks>
    private async ValueTask<CapabilityUsage?> UsageOfAsync(IStatefulCapability capability, DataScope scope, CancellationToken cancellation)
    {
        try
        {
            return await capability.UsageAsync(scope, cancellation);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogError(e, "Failed to read the usage of capability {Capability} of lambda #{LambdaId}", capability.Id, scope.LambdaId);

            return null;
        }
    }

    /// <summary>
    /// How many tables the app keeps in its database - Evolve's history of
    /// its migrations among them, since it is a table the app made.
    /// </summary>
    private async ValueTask<int> CountTablesAsync(long lambdaId, long? featureId, CancellationToken cancellation)
    {
        await using var connection = await stores.OpenForReadingAsync(lambdaId, featureId, cancellation);

        if (connection == null)
        {
            return 0;
        }

        return (await provider.TablesAsync(connection, cancellation)).Count(t => !t.View);
    }

    #endregion

    #region Helpers

    /// <summary>
    /// The capability keeping data of the given id.
    /// </summary>
    private IStatefulCapability Stateful(string? id)
        => capabilities.Require(id?.Trim().ToLowerInvariant() ?? "") as IStatefulCapability
        ?? throw LambdaException.NotFound($"The capability '{id}' keeps no data. These do: {string.Join(", ", capabilities.Installed.OfType<IStatefulCapability>().Select(c => c.Id))}.");

    private async ValueTask<long> RequireIdAsync(string privateKey, CancellationToken cancellation)
        => await meta.GetIdAsync(privateKey, cancellation) ?? throw LambdaException.NotFound("This lambda does not exist (or has been deleted).");

    private async ValueTask<IReadOnlyDictionary<string, DataSwitch>> ReadAsync(long lambdaId, IReadOnlyList<IStatefulCapability> kept, CancellationToken cancellation)
    {
        await using var database = await databases.CreateDbContextAsync(cancellation);

        return await DataSwitches.ReadAsync(database, lambdaId, kept, cancellation);
    }

    /// <remarks>
    /// Without a cancellation token: it follows what was begun - a database
    /// made, data about to be deleted - and is written whoever leaves.
    /// </remarks>
    private async ValueTask RecordAsync(long lambdaId, string capability, bool enabled)
    {
        await using var database = await databases.CreateDbContextAsync();

        var row = await database.CapabilityActivations.FirstOrDefaultAsync(s => s.LambdaId == lambdaId && s.Capability == capability);

        if (row == null)
        {
            database.CapabilityActivations.Add(new CapabilityActivationEntity { LambdaId = lambdaId, Capability = capability, Active = enabled, Changed = DateTime.UtcNow });
        }
        else
        {
            row.Active = enabled;
            row.Changed = DateTime.UtcNow;
        }

        await database.SaveChangesAsync();

        // a lambda reads whether it has secrets and a database as it uses them
        secrets.Invalidate(lambdaId);
        stores.Invalidate(lambdaId);

        // and it prepares its database while it starts - migrating it, most
        // often - so a database that came or went is started with again, the
        // previews of its features included, on the next request each gets;
        // any other capability switched is part of what the lambda is built
        // with, which rebuilds it as it is resolved next
        if (capability == DataKinds.DatabaseId)
        {
            deployments.EvictAll(lambdaId);
        }
    }

    #endregion

}
