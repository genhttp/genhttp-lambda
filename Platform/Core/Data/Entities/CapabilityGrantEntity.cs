namespace GenHTTP.Lambda.Data.Entities;

/// <summary>
/// What was decided about a capability for one lambda: its owner asked for
/// it, or the operator allowed or declined it.
/// </summary>
/// <remarks>
/// Only a decision is stored. A lambda without a row for a capability may use
/// it as the rule of its tier says, so nothing is written for what a tier
/// allows anyway. A decision about the lambda comes before the rule, either
/// way (see <c>CapabilityAccess</c>). Kept by the id of the capability, so
/// what was decided about one its host no longer installs is there when it
/// is back.
/// </remarks>
public sealed class CapabilityGrantEntity
{

    public long LambdaId { get; set; }

    /// <summary>
    /// The id of the capability.
    /// </summary>
    public required string Capability { get; set; }

    public CapabilityGrantStatus Status { get; set; }

    /// <summary>
    /// Since when it stands as it does: when it was asked for, allowed or
    /// declined.
    /// </summary>
    public DateTime Changed { get; set; }

    /// <summary>
    /// What the owner said it is for - kept once it is decided, so the
    /// operator can read later what they allowed.
    /// </summary>
    public string? Purpose { get; set; }

    /// <summary>
    /// What the operator said deciding it, which the owner reads.
    /// </summary>
    public string? Note { get; set; }

    public LambdaEntity? Lambda { get; set; }

}
