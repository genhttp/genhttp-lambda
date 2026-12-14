using GenHTTP.Lambda.Api;

namespace GenHTTP.Lambda.Services.Data;

/// <summary>
/// The room the data of each lambda may take - its database and its
/// workspace together - and the tier that decides it, held in memory.
/// </summary>
/// <remarks>
/// Read on every connection a lambda opens to its database and every file it
/// writes, and by the capabilities of the host (<c>ICapabilityLimits</c>):
/// read through what the lambda has now rather than compiled in, so a lambda
/// moved to another tier, or given room of its own by the operator, keeps
/// running as it is and is held to the new room from its next write on.
/// Read again once something about it changed (<see cref="Invalidate"/>),
/// never on every call.
/// </remarks>
public interface IDataAllowance
{

    /// <summary>
    /// The tier the lambda is in - the one with the least room for one that
    /// is gone.
    /// </summary>
    ValueTask<LambdaTier> TierOfAsync(long lambdaId, CancellationToken cancellation = default);

    /// <summary>
    /// The room the data of the lambda may take: what the operator gave it,
    /// or what its tier allows.
    /// </summary>
    ValueTask<long> BytesOfAsync(long lambdaId, CancellationToken cancellation = default);

    /// <summary>
    /// Forgets what is held for a lambda, so the next read reads what is
    /// stored - after it moved to another tier, or the operator gave it room
    /// of its own.
    /// </summary>
    void Invalidate(long lambdaId);

}
