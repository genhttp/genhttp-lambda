using GenHTTP.Lambda.Services.Capabilities.Model;
using GenHTTP.Lambda.Services.Meta.Model;
using GenHTTP.Lambda.Services.Deployment.Model;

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

    #region Offered

    /// <summary>
    /// The capabilities the installation offers - those some tier lets its
    /// lambdas use or ask for - with what each tier allows of them.
    /// </summary>
    IReadOnlyList<CapabilityDescription> Offered { get; }

    /// <summary>
    /// One capability, with what it offers and how it is used: read before a
    /// lambda asks for it, so whoever asks can tell whether it fits.
    /// </summary>
    /// <param name="origin">The address it was asked at, for where the installation names none</param>
    CapabilityDescription Read(string capability, string origin);

    #endregion

    #region Owner

    /// <summary>
    /// Where every capability stands for a lambda: whether it may use it,
    /// what was decided, what it would take otherwise, and what those
    /// keeping data hold.
    /// </summary>
    /// <remarks>
    /// One no tier offers is left out, unless the lambda has it anyway.
    /// </remarks>
    /// <param name="feature">A feature whose copy of the data to measure, rather than the lambda's own</param>
    /// <param name="version">A version whose code tells which of them it uses - read once a version</param>
    /// <param name="files">Code that tells instead, read as asked: a feature's, which changes</param>
    ValueTask<IReadOnlyList<CapabilityStanding>> DescribeAsync(string privateKey, string? feature = null, int? version = null,
                                                             IReadOnlyList<VersionFile>? files = null, CancellationToken cancellation = default);

    /// <summary>
    /// Where every capability stands for a lambda, as its summary shows it:
    /// without measuring what those keeping data hold, which the summary
    /// does itself.
    /// </summary>
    /// <param name="version">The version whose code tells which of them it uses, if any</param>
    ValueTask<IReadOnlyList<CapabilityStanding>> StandingsAsync(string privateKey, int? version, CancellationToken cancellation = default);

    /// <summary>
    /// What was decided about one capability of a lambda, and whether it may
    /// use it.
    /// </summary>
    ValueTask<CapabilityGrantInfo> GetAsync(string privateKey, string capability, CancellationToken cancellation = default);

    /// <summary>
    /// Switches a capability keeping data on, which the lambda may use from
    /// its next request on. Nothing happens if it is on already, or keeps no
    /// data - it is used as soon as it is granted then.
    /// </summary>
    /// <remarks>
    /// Refused where the lambda may not use it, saying what it would take.
    /// </remarks>
    ValueTask<CapabilityStanding> EnableAsync(string privateKey, string capability, VersionAuthor? author = null, CancellationToken cancellation = default);

    /// <summary>
    /// Switches a capability keeping data off, deleting everything it held -
    /// the copies of the lambda's features included.
    /// </summary>
    /// <remarks>
    /// The owner's alone, which the doors hold to. Whether the lambda may use
    /// it does not matter: what it kept is theirs to delete either way.
    /// </remarks>
    ValueTask<CapabilityStanding> DisableAsync(string privateKey, string capability, CancellationToken cancellation = default);

    /// <summary>
    /// Asks the operator for a capability the lambda's tier does not allow
    /// but lets it ask for, saying what it is for.
    /// </summary>
    /// <remarks>
    /// Asking for one it already may use changes nothing; asking again
    /// replaces what was said. Refused where its tier denies it.
    /// </remarks>
    ValueTask<CapabilityStanding> RequestAsync(string privateKey, string capability, string? purpose, VersionAuthor? author = null,
                                               CancellationToken cancellation = default);

    /// <summary>
    /// Takes a request back, or gives up what the operator allowed: the
    /// lambda is left with what its tier allows.
    /// </summary>
    /// <remarks>
    /// The owner's alone, which the doors hold to.
    /// </remarks>
    ValueTask<CapabilityStanding> WithdrawAsync(string privateKey, string capability, CancellationToken cancellation = default);

    #endregion

    #region Operator

    /// <summary>
    /// Every installed capability as the operator sets it up - offered or
    /// not, the platform's own first.
    /// </summary>
    IReadOnlyList<CapabilitySetting> Settings { get; }

    /// <summary>
    /// Allows a lambda a capability, or declines it - asked for or not.
    /// </summary>
    /// <remarks>
    /// Declining takes back what was allowed, and what its tier allows as
    /// well: a decision about the lambda comes before its tier's rule. It
    /// deletes nothing the lambda kept. Allowing may give its data other room
    /// at once (<see cref="Meta.ILambdaHosting.ChangeDataLimitAsync"/>).
    /// </remarks>
    /// <param name="dataBytes">Allowing, the room its data may take from now on - its database and its workspace together; nothing leaves it as it is</param>
    ValueTask<CapabilityGrantInfo> DecideAsync(string privateKey, string capability, bool allow, string? note, long? dataBytes = null,
                                               CancellationToken cancellation = default);

    /// <summary>
    /// The lambdas that asked for a capability and wait, the longest waiting
    /// first, then what the operator decided for one - allowed or declined -
    /// the newest first, to be looked at again.
    /// </summary>
    /// <param name="capability">Only those of this capability, or of every one</param>
    ValueTask<IReadOnlyList<CapabilityGrantListing>> ListAsync(string? capability = null, CancellationToken cancellation = default);

    #endregion

}
