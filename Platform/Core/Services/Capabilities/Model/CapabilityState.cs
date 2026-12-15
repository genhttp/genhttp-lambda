namespace GenHTTP.Lambda.Services.Capabilities.Model;

/// <summary>
/// Where a capability stands for one lambda, as its owner and an agent are
/// told: whether it may be used now, and what it would take otherwise.
/// </summary>
/// <remarks>
/// Worked out from the rule of the lambda's tier, what was decided about the
/// lambda and whether its owner switched it on - never stored, so a member's
/// number only orders them. Named by <see cref="CapabilityStateNames"/>.
/// </remarks>
public enum CapabilityState
{

    /// <summary>
    /// The lambda may use it, and has it: granted, and switched on where it
    /// keeps data.
    /// </summary>
    Active = 0,

    /// <summary>
    /// Granted, but it keeps data and is switched off: switching it on is all
    /// it takes.
    /// </summary>
    Available = 1,

    /// <summary>
    /// Not granted, but the tier lets its owner ask the operator.
    /// </summary>
    Requestable = 2,

    /// <summary>
    /// Asked for, and waiting for the operator.
    /// </summary>
    Pending = 3,

    /// <summary>
    /// The operator declined it for the lambda. Its owner may ask again.
    /// </summary>
    Denied = 4,

    /// <summary>
    /// Not offered to lambdas of its tier: another tier would have it, where
    /// any does.
    /// </summary>
    Unavailable = 5

}
