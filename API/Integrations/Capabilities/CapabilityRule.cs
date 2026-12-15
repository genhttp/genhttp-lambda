namespace GenHTTP.Lambda.Api.Capabilities;

/// <summary>
/// What a tier allows of a capability, while nothing was decided about the
/// lambda itself.
/// </summary>
/// <remarks>
/// Stored by name in the settings of the installation; the numbers order the
/// rules from the least they allow.
/// </remarks>
public enum CapabilityRule
{

    /// <summary>
    /// No lambda of the tier may use it, unless the operator granted it to
    /// one.
    /// </summary>
    Deny = 0,

    /// <summary>
    /// A lambda of the tier may ask for it, saying why, and the operator
    /// decides. Not for the installation's own tiers, whose lambdas have no
    /// owner who could ask.
    /// </summary>
    Ask = 1,

    /// <summary>
    /// Every lambda of the tier may use it, unless the operator refused it to
    /// one.
    /// </summary>
    Allow = 2

}
