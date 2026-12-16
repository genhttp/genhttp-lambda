using GenHTTP.Lambda.Api.Capabilities;

namespace GenHTTP.Lambda.Services.Capabilities.Model;

/// <summary>
/// A lambda as the operator's list of requests shows it: which, and where its
/// request for one capability stands.
/// </summary>
/// <param name="LambdaId">Its id, for whatever the list is put together with</param>
/// <param name="PublicKey">Its public key</param>
/// <param name="Tier">The name of its tier</param>
/// <param name="ActiveVersion">The version it serves, or nothing while it is offline</param>
/// <param name="Blocked">Since when it is blocked, or nothing</param>
/// <param name="Grant">Where it stands</param>
/// <param name="Info">How the capability describes itself</param>
/// <param name="Stateful">Whether the capability keeps data</param>
/// <param name="Uses">Whether the code of its version online, or of its newest, uses the capability - as far as what is written tells</param>
/// <param name="Chooses">What the lambda's code chooses through the capability once allowed, whatever its request says; nothing where it chooses nothing</param>
public sealed record CapabilityGrantListing(long LambdaId, string PublicKey, string Tier, int? ActiveVersion, DateTime? Blocked, CapabilityGrantInfo Grant,
                                            CapabilityInfo Info, bool Stateful, bool Uses, string? Chooses = null);
