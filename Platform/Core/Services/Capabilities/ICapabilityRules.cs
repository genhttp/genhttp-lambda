using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Data;
using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Capabilities.Model;
using GenHTTP.Lambda.Services.Data;
using GenHTTP.Lambda.Services.Deployment.Model;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// What each tier allows of the capabilities, and what a lambda may use of
/// them: the rule of its tier, and what was decided about the lambda.
/// </summary>
/// <remarks>
/// Every place that asks - what a lambda is compiled with, what its owner and
/// an agent are told, what the panel lists - asks here, so they cannot come
/// to different answers. The rules are read once as the platform starts and
/// kept in memory, written through when the operator changes one, as the
/// limits are: serving asks for them on every lambda it resolves.
/// </remarks>
public interface ICapabilityRules
{

    /// <summary>
    /// What the tier allows of the capability while nothing was decided about
    /// a lambda - as the operator set it, or as the capability comes.
    /// </summary>
    /// <remarks>
    /// Ask reads as Deny in a tier without owners to ask (<c>TierPolicy.Asks</c>),
    /// and a capability that is not installed is denied.
    /// </remarks>
    CapabilityRule RuleOf(string capability, LambdaTier tier);

    /// <summary>
    /// Whether any tier lets its lambdas use the capability, or ask for it.
    /// </summary>
    /// <remarks>
    /// One denied in every tier is disabled: left out of what agents are told,
    /// unless a lambda has it anyway - allowed by the operator, or holding
    /// data from before.
    /// </remarks>
    bool IsOffered(string capability);

    /// <summary>
    /// The rules of every installed capability, in every tier.
    /// </summary>
    IReadOnlyList<TierRules> Rules { get; }

    /// <summary>
    /// Replaces what the tiers allow of one capability.
    /// </summary>
    /// <remarks>
    /// Refuses Ask for a tier without owners. What was decided about single
    /// lambdas stays as it was: it comes before the rule, either way. A tier
    /// that comes to allow the capability answers the requests waiting for it
    /// there; one that no longer allows it keeps what its lambdas had
    /// switched on as it came (see <see cref="KeepDefaultsAsync"/>).
    /// </remarks>
    /// <returns>The rules saved, and those they replaced</returns>
    ValueTask<(TierRules Saved, TierRules Previous)> SaveAsync(string capability, IReadOnlyDictionary<LambdaTier, CapabilityRule> rules,
                                                            CancellationToken cancellation = default);

    /// <summary>
    /// Whether a lambda of this tier, with this decided about it, may use the
    /// capability.
    /// </summary>
    bool Grants(string capability, LambdaTier tier, CapabilityGrantStatus? status);

    /// <summary>
    /// What may be said about one capability of a lambda, to whoever may read
    /// the lambda.
    /// </summary>
    CapabilityGrantInfo Describe(string capability, LambdaTier tier, CapabilityGrantEntity? decided);

    /// <summary>
    /// The tiers whose lambdas may use a capability or ask for it, but the
    /// given one - and the demos, which nobody is moved to.
    /// </summary>
    IReadOnlyList<LambdaTier> OfferedIn(string capability, LambdaTier but);

    /// <summary>
    /// What a lambda of this tier, with this decided about it, is told where
    /// it may not use a capability: why, and how it might come to.
    /// </summary>
    string Refusal(string capability, LambdaTier tier, CapabilityGrantEntity? decided);

    /// <summary>
    /// Refuses what would add to what a capability keeps for a lambda, where
    /// the lambda may not use it.
    /// </summary>
    /// <remarks>
    /// What it kept from before is still its owner's: read, exported, deleted,
    /// switched off. Asked by what writes on the owner's behalf - a file, a
    /// secret, a row - so nothing lands where the lambda itself could not
    /// have put it.
    /// </remarks>
    ValueTask RequireGrantedAsync(long lambdaId, string capability, CancellationToken cancellation = default);

    /// <summary>
    /// Whether a lambda has a capability that keeps data switched on: as its
    /// owner or an agent switched it, or - where nobody did - as the
    /// capability comes, while the lambda may use it.
    /// </summary>
    /// <param name="capability">The id of the capability</param>
    /// <param name="switched">How it was switched, or nothing where it never was</param>
    bool IsOn(string capability, LambdaTier tier, CapabilityGrantStatus? status, bool? switched);

    /// <summary>
    /// Whether a lambda has a capability that keeps data switched on (see
    /// <see cref="IsOn"/>), read in the context of whoever asks.
    /// </summary>
    ValueTask<bool> IsOnAsync(LambdaDbContext database, long lambdaId, string capability, CancellationToken cancellation = default);

    /// <summary>
    /// How a lambda has each capability that keeps data: switched on or off
    /// (see <see cref="IsOn"/>), and when it was switched.
    /// </summary>
    ValueTask<IReadOnlyDictionary<string, DataSwitch>> SwitchesAsync(LambdaDbContext database, long lambdaId, CancellationToken cancellation = default);

    /// <summary>
    /// What a lambda is compiled with: the capabilities it may use, and which
    /// of them its owner switched off.
    /// </summary>
    /// <remarks>
    /// What is switched off is read as switched, or as it comes - whether it
    /// is granted or not, so being granted one later does not build what is
    /// online again for that alone.
    /// </remarks>
    ValueTask<BuildSettings> SettingsOfAsync(LambdaDbContext database, long lambdaId, LambdaTier tier, CancellationToken cancellation = default);

    /// <summary>
    /// The capabilities keeping data that a lambda may use and has switched
    /// on: what a feature of it copies.
    /// </summary>
    ValueTask<IReadOnlyList<IStatefulCapability>> ActiveAsync(LambdaDbContext database, long lambdaId, CancellationToken cancellation = default);

    /// <summary>
    /// Takes back the requests of a lambda moving from one tier to another
    /// that the new tier answers: those for what it allows where the old one
    /// did not. Tracked by the given context, which the caller saves.
    /// </summary>
    /// <returns>How many it took back</returns>
    ValueTask<int> AnswerRequestsAsync(LambdaDbContext database, long lambdaId, LambdaTier from, LambdaTier to, CancellationToken cancellation = default);

    /// <summary>
    /// Writes down what a lambda has switched on only as it comes, where it
    /// may no longer use it once what is about to change has - so what it
    /// kept is still its owner's to read, export and delete.
    /// </summary>
    /// <remarks>
    /// Asked before anything that may take a grant away from a lambda: a
    /// move to another tier, a decline, a grant given up. A rule saved for a
    /// whole tier does it for its lambdas (<see cref="SaveAsync"/>). Kept as
    /// switched on without a time, as it came.
    /// </remarks>
    /// <param name="grantedAfter">Whether the lambda may still use a capability afterwards, by its id and what was decided about it</param>
    ValueTask KeepDefaultsAsync(LambdaEntity lambda, Func<string, CapabilityGrantStatus?, bool> grantedAfter, CancellationToken cancellation = default);

    /// <summary>
    /// What a lambda that does not exist yet would be compiled with in this
    /// tier: what it allows, every capability as it comes.
    /// </summary>
    BuildSettings SettingsFor(LambdaTier tier);

}
