using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;

namespace GenHTTP.Lambda.Services.Capabilities.Model;

/// <summary>
/// What each tier allows of one capability while nothing was decided about a
/// lambda.
/// </summary>
/// <param name="Capability">The id of the capability</param>
/// <param name="Rules">The rule of every tier, Ask already read as Deny where a tier has nobody to ask</param>
/// <param name="Saved">Whether the operator saved them, rather than leaving them as the capability comes</param>
public sealed record TierRules(string Capability, IReadOnlyDictionary<LambdaTier, CapabilityRule> Rules, bool Saved)
{

    /// <summary>
    /// Whether no tier allows it, or lets anybody ask: it is not offered, and
    /// only a lambda the operator granted it to may use it.
    /// </summary>
    public bool Disabled => Rules.Values.All(r => r == CapabilityRule.Deny);

}
