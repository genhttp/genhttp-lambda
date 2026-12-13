namespace GenHTTP.Lambda.Data.Entities;

/// <summary>
/// That the owner of a lambda - or an agent - switched a capability that
/// keeps data on or off.
/// </summary>
/// <remarks>
/// Only a choice is stored. A lambda without a row for a capability has it as
/// the capability comes by default (<c>IStatefulCapability.EnabledByDefault</c>),
/// so the workspace every lambda always had needs no row, and a capability
/// added later needs none either. Whether the lambda may use it at all is
/// another decision, the operator's (<see cref="CapabilityGrantEntity"/>).
/// </remarks>
public sealed class CapabilityActivationEntity
{

    public long LambdaId { get; set; }

    /// <summary>
    /// The id of the capability.
    /// </summary>
    public required string Capability { get; set; }

    public bool Active { get; set; }

    /// <summary>
    /// When it was last switched.
    /// </summary>
    public DateTime Changed { get; set; }

    public LambdaEntity? Lambda { get; set; }

}
