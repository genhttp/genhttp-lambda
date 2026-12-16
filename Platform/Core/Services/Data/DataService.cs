using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Data;
using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Databases;
using GenHTTP.Lambda.Services.Deployment;
using GenHTTP.Lambda.Services.Features;
using GenHTTP.Lambda.Services.Meta;
using GenHTTP.Lambda.Services.Secrets;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Services.Data;

/// <summary>
/// Keeps which capabilities keeping data each lambda has switched on, and
/// measures what they hold.
/// </summary>
/// <remarks>
/// Each capability says what it keeps and what it may keep, the platform's
/// own - the database, the workspace, the secrets - as a capability of the
/// host's does (<see cref="IStatefulCapability.UsageAsync"/>).
/// </remarks>
public sealed class DataService(IDbContextFactory<LambdaDbContext> databases, ILambdaLookup meta, IFeatureService features, ISecretVault secrets,
                                IDatabaseVault stores, IDeploymentService deployments, ICapabilityCatalog capabilities, ICapabilityRules rules,
                                ILogger<DataService> logger) : IDataService
{

    #region Functionality

    public async ValueTask<IReadOnlyList<DataStoreInfo>> ListAsync(string privateKey, string? feature = null, CancellationToken cancellation = default)
    {
        var id = await RequireIdAsync(privateKey, cancellation);

        long? featureId = feature != null ? (await features.RequireAsync(privateKey, feature, false, cancellation)).FeatureId : null;

        var kept = capabilities.Installed.OfType<IStatefulCapability>().ToList();

        var switches = await ReadAsync(id, cancellation);

        var described = new List<DataStoreInfo>();

        foreach (var capability in kept)
        {
            described.Add(await DescribeAsync(id, capability, switches[capability.Id], featureId, cancellation));
        }

        return described;
    }

    public async ValueTask<IReadOnlyDictionary<string, bool>> SwitchedOnAsync(long lambdaId, CancellationToken cancellation = default)
        => (await ReadAsync(lambdaId, cancellation)).ToDictionary(s => s.Key, s => s.Value.Enabled);

    public async ValueTask<DataStoreInfo> GetAsync(string privateKey, string kind, CancellationToken cancellation = default)
    {
        var wanted = Stateful(kind);

        var id = await RequireIdAsync(privateKey, cancellation);

        return await DescribeAsync(id, wanted, (await ReadAsync(id, cancellation))[wanted.Id], null, cancellation);
    }

    public async ValueTask<bool> SwitchAsync(long lambdaId, IStatefulCapability capability, bool on, CancellationToken cancellation = default)
    {
        if ((await ReadAsync(lambdaId, cancellation))[capability.Id].Enabled == on)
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
    /// <remarks>
    /// Asked while it is off too, where the lambda may switch it on, for the
    /// room it would have: what it says it keeps then is not counted, since
    /// switching it off deleted it. A capability the lambda may not use and
    /// does not keep anything of is not asked at all - it may reach a system
    /// of the host's, for a lambda that has nothing there.
    /// </remarks>
    private async ValueTask<DataStoreInfo> DescribeAsync(long lambdaId, IStatefulCapability capability, DataSwitch state, long? featureId, CancellationToken cancellation)
    {
        var usage = state.Enabled || state.Granted ? await UsageOfAsync(capability, new DataScope(lambdaId, featureId), cancellation) : null;

        var items = state.Enabled ? (int)Math.Clamp(usage?.Items ?? 0, 0, int.MaxValue) : 0;

        var used = state.Enabled ? usage?.Used ?? 0 : 0;

        return new DataStoreInfo(capability.Id, state.Enabled, capability.EnabledByDefault, state.Changed, items, used, usage?.Room ?? 0,
                                 usage?.MaxItems is { } most ? (int)Math.Clamp(most, 0, int.MaxValue) : null);
    }

    /// <summary>
    /// What a capability says it keeps, or nothing where it cannot say.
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

    private async ValueTask<IReadOnlyDictionary<string, DataSwitch>> ReadAsync(long lambdaId, CancellationToken cancellation)
    {
        await using var database = await databases.CreateDbContextAsync(cancellation);

        return await rules.SwitchesAsync(database, lambdaId, cancellation);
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
