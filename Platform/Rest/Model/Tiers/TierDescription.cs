using GenHTTP.Lambda.Api;
using GenHTTP.Api.Content.Documentation;

using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Meta;
using GenHTTP.Lambda.Services.Settings;

namespace GenHTTP.Lambda.Rest.Model;

/// <summary>
/// Describes a tier for the API.
/// </summary>
/// <remarks>
/// The tier is named by its identifier only; the label is a word for the
/// pages, and never what a client sends back.
/// </remarks>
public static class TierDescription
{

    /// <param name="connects">Whether a lambda of the tier connects to other servers while nothing was decided about it</param>
    public static TierResponse Of(TierPolicy policy, TierPolicy? above, bool connects) => new(
        LambdaTierNames.Name(policy.Tier),
        policy.Label,
        policy.MaxVersionBytes,
        policy.MaxDataBytes,
        policy.AnalyticsDays,
        connects,
        policy.OwnDomain,
        policy.ExpiresWhenUnused,
        policy.Installation,
        above == null ? null : LambdaTierNames.Name(above.Tier),
        above?.Label
    );

    public static TierResponse Of(ILimitsService limits, ICapabilityRules capabilities, LambdaTier tier)
        => Of(limits.PolicyOf(tier), limits.Above(tier), capabilities.RuleOf(CapabilityIds.Connectivity, tier) == CapabilityRule.Allow);

    /// <summary>
    /// Reads the tier a lambda is to be moved to, in any case.
    /// </summary>
    /// <remarks>
    /// <c>Free</c> and <c>Premium</c>, what the sandbox and production were
    /// called before, are read as them still, so a script written against an
    /// earlier release keeps working; nothing answers with them.
    /// </remarks>
    public static LambdaTier Parse(string tier) => LambdaTierNames.Read(tier);

}
