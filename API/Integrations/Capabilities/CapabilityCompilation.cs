using System.Reflection;

namespace GenHTTP.Lambda.Api.Capabilities;

/// <summary>
/// What a lambda is compiled with once it may use a capability - and without,
/// while it may not, so its code cannot reach it.
/// </summary>
/// <param name="Assemblies">
/// What the compiler is handed in addition: the assembly of the contract, or those of the framework a capability
/// allows - <c>System.Net.Http</c> for connecting. Handed to no lambda that may not use the capability.
/// </param>
/// <param name="Namespaces">
/// What the code of the lambda may name without importing it, and what tells the platform, where code that may
/// not use the capability names it, which capability it is missing
/// </param>
/// <param name="Binding">
/// The member the code reaches the capability by, or nothing for one that is only what the lambda is compiled with
/// </param>
public sealed record CapabilityCompilation(
    IReadOnlyList<Assembly> Assemblies,
    IReadOnlyList<string> Namespaces,
    CapabilityBinding? Binding = null
);
