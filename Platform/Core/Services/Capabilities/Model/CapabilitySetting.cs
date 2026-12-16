using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;

namespace GenHTTP.Lambda.Services.Capabilities.Model;

/// <summary>
/// An installed capability as the operator sets it up: what it is, what each
/// tier allows of it, and where its lambdas could ask for it.
/// </summary>
/// <param name="Id">Its id</param>
/// <param name="Info">How it describes itself</param>
/// <param name="BuiltIn">Whether it is one of the platform's own</param>
/// <param name="Stateful">Whether it keeps data, and is switched on and off</param>
/// <param name="EnabledByDefault">Whether one keeping data is on until its owner decides</param>
/// <param name="Rules">What each tier allows of it while nothing was decided about a lambda</param>
/// <param name="Saved">Whether the operator saved those, rather than leaving them as the platform or the host set them</param>
/// <param name="Askable">The tiers whose lambdas have an owner who could ask - the only ones where its rule may be Ask</param>
/// <param name="Offered">Whether some tier allows it or lets its lambdas ask; one no tier offers is disabled, and agents are not told about it</param>
/// <param name="Chooses">What a lambda that may use it chooses of what it reaches through it, from its surface; nothing where that is fixed</param>
public sealed record CapabilitySetting(string Id, CapabilityInfo Info, bool BuiltIn, bool Stateful, bool? EnabledByDefault,
                                       IReadOnlyDictionary<LambdaTier, CapabilityRule> Rules, bool Saved, IReadOnlyList<LambdaTier> Askable, bool Offered,
                                       string? Chooses);
