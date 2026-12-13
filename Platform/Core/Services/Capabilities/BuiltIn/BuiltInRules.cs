using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// What the platform's own capabilities allow in each tier until the operator
/// says otherwise.
/// </summary>
internal static class BuiltInRules
{

    /// <summary>
    /// Allowed in every tier: the data a lambda keeps, which its owner switches
    /// on as it needs it - the demos included, which keep records.
    /// </summary>
    public static IReadOnlyDictionary<LambdaTier, CapabilityRule> Everywhere { get; }
        = Enum.GetValues<LambdaTier>().ToDictionary(t => t, _ => CapabilityRule.Allow);

}
