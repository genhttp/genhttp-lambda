namespace GenHTTP.Lambda.Api.Capabilities;

/// <summary>
/// The limits of the installation as they stand, for a capability to keep a
/// lambda to.
/// </summary>
/// <remarks>
/// Read when they are needed rather than when the capability is built: the
/// operator changes them while the platform runs, and a lambda moved to
/// another tier keeps running as it is - what it may have from then on is
/// read on its next call. Answered from memory, so reading costs nothing.
/// </remarks>
public interface ICapabilityLimits
{

    /// <summary>
    /// The tier the lambda is in.
    /// </summary>
    ValueTask<LambdaTier> TierOfAsync(long lambdaId, CancellationToken cancellation = default);

    /// <summary>
    /// The room the data of a lambda may take - its database and its
    /// workspace together - as its tier allows or the operator set for it.
    /// </summary>
    ValueTask<long> DataBytesOfAsync(long lambdaId, CancellationToken cancellation = default);

}
