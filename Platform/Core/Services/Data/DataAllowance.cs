using System.Collections.Concurrent;

using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Data;
using GenHTTP.Lambda.Services.Settings;

using Microsoft.EntityFrameworkCore;

namespace GenHTTP.Lambda.Services.Data;

/// <summary>
/// Reads the tier and the room of each lambda's data from the platform's
/// records once, and again only after something about it changed.
/// </summary>
/// <remarks>
/// What the database integration, the workspace and the capabilities of the
/// host each needed of a lambda, kept apart from all of them: the room is the
/// lambda's, which they share.
/// </remarks>
public sealed class DataAllowance(IDbContextFactory<LambdaDbContext> databases, ILimitsService limits) : IDataAllowance
{
    private readonly ConcurrentDictionary<long, Snapshot> _snapshots = [];

    /// <summary>
    /// How often a lambda moved to another tier or was given other room, so
    /// a snapshot read while that happened is known to be old.
    /// </summary>
    private readonly ConcurrentDictionary<long, long> _generations = [];

    #region Functionality

    public async ValueTask<LambdaTier> TierOfAsync(long lambdaId, CancellationToken cancellation = default) => (await CurrentAsync(lambdaId)).Tier;

    /// <remarks>
    /// The limit of the tier is read as it is now, so what the operator
    /// changes of a tier holds from the next write on without anything being
    /// read again.
    /// </remarks>
    public async ValueTask<long> BytesOfAsync(long lambdaId, CancellationToken cancellation = default)
    {
        var snapshot = await CurrentAsync(lambdaId);

        return snapshot.DataBytes ?? limits.PolicyOf(snapshot.Tier).MaxDataBytes;
    }

    public void Invalidate(long lambdaId) => _generations.AddOrUpdate(lambdaId, 1, (_, was) => was + 1);

    #endregion

    #region Reading

    /// <remarks>
    /// What is held is answered with a task that has completed; only a
    /// snapshot that has to be read again is awaited.
    /// </remarks>
    private ValueTask<Snapshot> CurrentAsync(long lambdaId)
    {
        var generation = _generations.GetValueOrDefault(lambdaId);

        if (_snapshots.TryGetValue(lambdaId, out var known) && known.Generation == generation)
        {
            return ValueTask.FromResult(known);
        }

        return ReloadAsync(lambdaId, generation);
    }

    /// <summary>
    /// Reads the snapshot again and keeps it, taken with the generation read
    /// before it - so a change landing while it loads leaves it old, and the
    /// next read loads again.
    /// </summary>
    /// <remarks>
    /// Without a cancellation token: what is read is kept for every read
    /// after, not only for the one asking.
    /// </remarks>
    private async ValueTask<Snapshot> ReloadAsync(long lambdaId, long generation)
    {
        await using var database = await databases.CreateDbContextAsync();

        var lambda = await database.Lambdas.AsNoTracking()
                                   .Where(l => l.Id == lambdaId)
                                   .Select(l => new { l.Tier, l.DataBytes })
                                   .FirstOrDefaultAsync();

        // a lambda that is gone has the least room of any tier until
        // whatever still holds it lets go
        var loaded = new Snapshot(generation, lambda?.Tier ?? LambdaTier.Sandbox, lambda?.DataBytes);

        _snapshots[lambdaId] = loaded;

        return loaded;
    }

    #endregion

    /// <param name="Tier">The tier of the lambda, which decides its room unless the operator gave it room of its own</param>
    /// <param name="DataBytes">The room the operator gave its data rather than its tier's, if they did</param>
    private sealed record Snapshot(long Generation, LambdaTier Tier, long? DataBytes);

}
