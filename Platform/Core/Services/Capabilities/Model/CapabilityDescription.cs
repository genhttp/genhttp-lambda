using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;

namespace GenHTTP.Lambda.Services.Capabilities.Model;

/// <summary>
/// A capability as the installation offers it, before any lambda has it:
/// what it is, what each tier allows of it and - asked for one - how it is
/// used.
/// </summary>
/// <remarks>
/// Read before a lambda asks for it, so whoever asks can tell whether it is
/// what they need, and say what for.
/// </remarks>
/// <param name="Capability">Its id</param>
/// <param name="Info">How it describes itself</param>
/// <param name="Stateful">Whether it keeps data, and is switched on and off</param>
/// <param name="EnabledByDefault">Whether a lambda has it switched on until its owner decides, for one that keeps data</param>
/// <param name="Rules">What each tier whose lambdas have owners allows of it</param>
/// <param name="Guide">What it offers and how it is used, in Markdown, where it was asked for</param>
/// <param name="Chooses">What a lambda that may use it chooses of what it reaches through it, from its surface; nothing where that is fixed</param>
public sealed record CapabilityDescription(string Capability, CapabilityInfo Info, bool Stateful, bool? EnabledByDefault,
                                           IReadOnlyDictionary<LambdaTier, CapabilityRule> Rules, string? Guide, string? Chooses);
