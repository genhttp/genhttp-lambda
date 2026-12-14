using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Data.Entities;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// The words a lambda that may not use a capability is told in, whichever
/// door it came through.
/// </summary>
/// <remarks>
/// Switching one on, asking for one, writing into what one kept from before:
/// each says why not and what would help in the same words, so an agent
/// learns them once.
/// </remarks>
internal static class CapabilityRefusals
{

    /// <summary>
    /// Why a lambda of the given tier, with the given decided about it, may
    /// not use a capability - and how it might come to.
    /// </summary>
    /// <param name="elsewhere">The other tiers whose lambdas may use it or ask for it</param>
    public static string NotGranted(ICapability capability, LambdaTier tier, CapabilityRule rule, CapabilityGrantEntity? decided, IReadOnlyList<LambdaTier> elsewhere)
        => decided?.Status switch
        {
            CapabilityGrantStatus.Requested => $"'{capability.Id}' was asked for and waits for the operator: switch it on once it is allowed.",
            CapabilityGrantStatus.Declined => $"The operator declined '{capability.Id}' for this lambda{(decided.Note is { } note ? $": {note}" : ".")} Its owner may ask again with request_capability.",
            _ when rule == CapabilityRule.Ask
                => $"'{capability.Id}' needs the operator's permission in the tier {LambdaTierNames.Name(tier)}: ask with request_capability, saying what it is for{Hint(capability)}.",
            _ => $"'{capability.Id}' is not offered to lambdas of the tier {LambdaTierNames.Name(tier)} here.{Elsewhere(elsewhere)}"
        };

    /// <summary>
    /// What the request hint of a capability adds to a sentence asking for
    /// it, or nothing where it has none.
    /// </summary>
    public static string Hint(ICapability capability)
        => capability.Info.RequestHint is { Length: > 0 } hint ? $" - {char.ToLowerInvariant(hint[0])}{hint[1..].TrimEnd('.')}" : string.Empty;

    /// <summary>
    /// Which other tiers have a capability, as a sentence - or nothing where none does.
    /// </summary>
    public static string Elsewhere(IReadOnlyList<LambdaTier> tiers)
        => tiers.Count > 0
            ? $" Lambdas of the tier {string.Join(" or ", tiers.Select(LambdaTierNames.Name))} may have it, which the operator assigns."
            : string.Empty;

}
