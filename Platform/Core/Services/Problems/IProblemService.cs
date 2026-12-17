using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Problems.Model;

namespace GenHTTP.Lambda.Services.Problems;

/// <summary>
/// The problems of the installation: what the operator sees and decides, and
/// what the platform resolves as the lambdas change.
/// </summary>
/// <remarks>
/// What notices a problem tells <see cref="IProblemReporter"/>, which holds it
/// until it is written; everything that reads the problems writes what is
/// held first, so the operator sees what this server noticed a moment ago.
/// </remarks>
public interface IProblemService
{

    #region The operator's

    /// <summary>
    /// A page of the problems asked for, the one seen last first.
    /// </summary>
    /// <param name="page">Which page, counting from 0</param>
    ValueTask<ProblemPage> ListAsync(ProblemQuery query, int page, CancellationToken cancellation = default);

    /// <summary>
    /// A problem, or nothing where there is none of the id.
    /// </summary>
    ValueTask<Problem?> ReadAsync(long id, CancellationToken cancellation = default);

    /// <summary>
    /// Takes an open problem out of what waits for the operator for as long as
    /// its cause lasts, as it happens again on any server.
    /// </summary>
    /// <exception cref="Meta.LambdaException">There is no such problem, or it is resolved</exception>
    ValueTask<Problem> DismissAsync(long id, string? note, CancellationToken cancellation = default);

    /// <summary>
    /// Closes an open or dismissed problem: what happens again is a problem of
    /// its own.
    /// </summary>
    /// <exception cref="Meta.LambdaException">There is no such problem, or it is resolved</exception>
    ValueTask<Problem> ResolveAsync(long id, string? note, CancellationToken cancellation = default);

    /// <summary>
    /// What waits for the operator: how many problems are open, and which
    /// lambdas the newest are about.
    /// </summary>
    ValueTask<ProblemAttention> AttentionAsync(CancellationToken cancellation = default);

    /// <summary>
    /// The problems of a lambda that are open or dismissed, the one seen last
    /// first.
    /// </summary>
    ValueTask<IReadOnlyList<Problem>> OfLambdaAsync(long lambdaId, CancellationToken cancellation = default);

    #endregion

    #region The platform's

    /// <summary>
    /// Resolves what is over now that a lambda changed: as another version
    /// went online, the build problems of every other; as it was taken
    /// offline or blocked, every one.
    /// </summary>
    /// <remarks>
    /// Never throws, as it is called once the lambda changed: a problem it
    /// fails to settle is found by the next reconciliation.
    /// </remarks>
    /// <param name="online">The version it has online now, where it has one</param>
    ValueTask SettleLambdaAsync(long lambdaId, ProblemResolution resolution, int? online = null, CancellationToken cancellation = default);

    /// <summary>
    /// Resolves the problems of a deleted lambda and lets go of every one it
    /// had, which keep its public key.
    /// </summary>
    /// <remarks>
    /// Never throws, as it is called once the lambda is gone.
    /// </remarks>
    ValueTask DetachAsync(long lambdaId, CancellationToken cancellation = default);

    /// <summary>
    /// Resolves the problem of a kind and subject, if there is one - what
    /// failed was switched off.
    /// </summary>
    ValueTask SettleAsync(ProblemKind kind, string subject, ProblemResolution resolution, CancellationToken cancellation = default);

    /// <summary>
    /// Writes what this server noticed and has not written yet.
    /// </summary>
    ValueTask FlushAsync(CancellationToken cancellation = default);

    /// <summary>
    /// Removes the problems resolved longer ago than they are kept.
    /// </summary>
    ValueTask<int> PurgeAsync(DateTime? now = null, CancellationToken cancellation = default);

    #endregion

}
