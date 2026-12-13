using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Data.Entities;

namespace GenHTTP.Lambda.Services.Capabilities.Model;

/// <summary>
/// Whether a lambda may use a capability, and what was decided about that.
/// </summary>
/// <param name="Capability">The id of the capability</param>
/// <param name="Granted">Whether it may use it now: its tier allows it, or the operator did</param>
/// <param name="Rule">What its tier allows while nothing was decided about the lambda</param>
/// <param name="Status">What was decided - asked, allowed or declined - or nothing</param>
/// <param name="Changed">Since when it stands so</param>
/// <param name="Purpose">What the owner said it is for</param>
/// <param name="Note">What the operator said deciding it</param>
public sealed record CapabilityGrantInfo(string Capability, bool Granted, CapabilityRule Rule, CapabilityGrantStatus? Status, DateTime? Changed,
                                         string? Purpose, string? Note);
