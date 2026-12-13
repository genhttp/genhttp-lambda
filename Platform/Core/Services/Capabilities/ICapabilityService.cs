using GenHTTP.Lambda.Services.Capabilities.Model;
using GenHTTP.Lambda.Services.Meta.Model;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// What was decided about the capabilities of single lambdas: what their
/// owners ask for, and what the operator allows or declines.
/// </summary>
/// <remarks>
/// A decision comes before the rule of the lambda's tier, either way
/// (<see cref="ICapabilityRules.Grants"/>). Written through Entity Framework
/// like every change to a lambda, so serving finds out at once (see
/// <c>DatabaseChanges</c>): the lambda it resolves next carries the new
/// answer, and a build that used what was taken away is replaced on that
/// request. Taking a capability away never deletes what the lambda keeps of
/// it: switching off does, which is its owner's alone.
/// </remarks>
public interface ICapabilityService
{

    /// <summary>
    /// How long what the owner says a capability is for may be.
    /// </summary>
    const int MaxPurpose = 1000;

    /// <summary>
    /// How long what the operator says deciding it may be.
    /// </summary>
    const int MaxNote = 500;

    #region Owner

    /// <summary>
    /// Where a lambda stands with a capability.
    /// </summary>
    ValueTask<CapabilityGrantInfo> GetAsync(string privateKey, string capability, CancellationToken cancellation = default);

    /// <summary>
    /// Asks the operator for a capability the lambda's tier does not allow
    /// but lets it ask for, saying what it is for.
    /// </summary>
    /// <remarks>
    /// Asking for one it already may use changes nothing; asking again
    /// replaces what was said. Refused where its tier denies it.
    /// </remarks>
    ValueTask<CapabilityGrantInfo> RequestAsync(string privateKey, string capability, string? purpose, VersionAuthor? author = null,
                                                CancellationToken cancellation = default);

    /// <summary>
    /// Takes a request back, or gives up what the operator allowed: the
    /// lambda is left with what its tier allows.
    /// </summary>
    ValueTask<CapabilityGrantInfo> WithdrawAsync(string privateKey, string capability, CancellationToken cancellation = default);

    #endregion

    #region Operator

    /// <summary>
    /// Allows a lambda a capability, or declines it - asked for or not.
    /// </summary>
    ValueTask<CapabilityGrantInfo> DecideAsync(string privateKey, string capability, bool allow, string? note, CancellationToken cancellation = default);

    /// <summary>
    /// The lambdas that asked for a capability and wait, the longest waiting
    /// first, then those the operator allowed one, the newest first.
    /// </summary>
    /// <param name="capability">Only those of this capability, or of every one</param>
    ValueTask<IReadOnlyList<CapabilityGrantListing>> ListAsync(string? capability = null, CancellationToken cancellation = default);

    #endregion

}
