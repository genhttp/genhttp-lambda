namespace GenHTTP.Lambda.Api.Capabilities;

/// <summary>
/// A capability that keeps data for each lambda - its database, its
/// workspace, its secrets - and so is switched on before it is used, and
/// deletes what it kept when it is switched off.
/// </summary>
/// <remarks>
/// Two decisions are made about it: whether the lambda may use it at all,
/// which is the operator's (a grant), and whether it is switched on, which is
/// its owner's or an agent's (an activation). Only the owner switches one off,
/// since that deletes. Taking a grant away never deletes: the owner can still
/// read, export and delete what was kept.
///
/// The data is the lambda's, shared by all of its versions; a feature works
/// on a copy of it (<see cref="CopyAsync"/>), which is reset and discarded
/// with the feature. Each method is told whose data is meant
/// (<see cref="DataScope"/>) and reaches the infrastructure, so it is awaited.
/// </remarks>
public interface IStatefulCapability : ICapability
{

    /// <summary>
    /// Whether a lambda has the capability switched on until somebody
    /// switches it.
    /// </summary>
    bool EnabledByDefault { get; }

    /// <summary>
    /// Prepares what the lambda keeps its data in, before it is switched on -
    /// so its first use finds it.
    /// </summary>
    ValueTask ActivateAsync(DataScope scope, CancellationToken cancellation = default);

    /// <summary>
    /// Deletes what the lambda kept - its own and the copies of its features -
    /// once its owner switched the capability off.
    /// </summary>
    ValueTask DeactivateAsync(long lambdaId, CancellationToken cancellation = default);

    /// <summary>
    /// Copies what one scope kept into another: a lambda's data into the copy
    /// a new feature works on, or anew into it, when its test data is reset.
    /// </summary>
    /// <remarks>
    /// What the target held before is replaced.
    /// </remarks>
    ValueTask CopyAsync(DataScope source, DataScope target, CancellationToken cancellation = default);

    /// <summary>
    /// Deletes what one scope kept: the copy of a feature that was merged or
    /// deleted.
    /// </summary>
    ValueTask DeleteScopeAsync(DataScope scope, CancellationToken cancellation = default);

    /// <summary>
    /// Deletes everything kept for a lambda, which is gone.
    /// </summary>
    ValueTask DeleteAllAsync(long lambdaId, CancellationToken cancellation = default);

    /// <summary>
    /// How much one scope keeps, and may keep.
    /// </summary>
    /// <remarks>
    /// Asked while the capability is switched on for the lambda, and while it
    /// is off where the lambda may switch it on, for the room it would have
    /// (<see cref="CapabilityUsage.Room"/>): a scope it never prepared, or
    /// deleted, answers rather than failing. What it says it keeps is counted
    /// only while it is on - switching it off deleted it. Never asked for a
    /// lambda that may not use it and keeps nothing of it.
    /// </remarks>
    ValueTask<CapabilityUsage> UsageAsync(DataScope scope, CancellationToken cancellation = default);

}
