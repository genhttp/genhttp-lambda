using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Data;
using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Capabilities.Model;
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
    /// lambdas stays as it was: it comes before the rule, either way.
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
    /// What a lambda is compiled with: the capabilities it may use, and which
    /// of them its owner switched off.
    /// </summary>
    ValueTask<BuildSettings> SettingsOfAsync(LambdaDbContext database, long lambdaId, LambdaTier tier, CancellationToken cancellation = default);

    /// <summary>
    /// The capabilities keeping data that are switched on for a lambda,
    /// whether it may use them now or not: what a feature of it copies.
    /// </summary>
    ValueTask<IReadOnlyList<IStatefulCapability>> ActiveAsync(LambdaDbContext database, long lambdaId, CancellationToken cancellation = default);

    /// <summary>
    /// What a lambda that does not exist yet would be compiled with in this
    /// tier: what it allows, every capability as it comes.
    /// </summary>
    BuildSettings SettingsFor(LambdaTier tier);

}
