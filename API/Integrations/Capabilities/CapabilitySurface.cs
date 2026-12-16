using System.Reflection;

namespace GenHTTP.Lambda.Api.Capabilities;

/// <summary>
/// What a lambda may use of a capability once it is granted, and what of
/// what every lambda is compiled against belongs to the capability.
/// </summary>
/// <remarks>
/// <para>
/// The assemblies of a capability - <see cref="CapabilityCompilation.Assemblies"/>
/// and the assembly of its contract - are its own: a lambda is compiled with
/// them only where the capability is granted, and uses of them what the
/// surface allows, its contract always. What it claims (<see cref="Claims"/>)
/// is in the assemblies every lambda is compiled with, and refused to a
/// lambda that is not granted the capability.
/// </para>
/// <para>
/// A surface only narrows: the platform refuses inside it what it refuses
/// anywhere, and nothing a capability declares makes it allow what it does
/// not. Everything is named by identity - an <see cref="Assembly"/>, a
/// <see cref="Type"/>, a <see cref="MemberInfo"/>, a namespace checked
/// against the types there are - and checked as the platform starts: what
/// names nothing, or something outside the capability's own assemblies (or,
/// claimed, inside them), keeps it from starting, as does a contract that
/// hands the lambda a type the capability does not allow.
/// </para>
/// </remarks>
/// <param name="Assemblies">
/// Its own assemblies of which every public type is meant for lambdas - only where that is so: a client library that
/// can also reach files or the host is allowed by namespaces or types, or refused what it should not do
/// </param>
/// <param name="Namespaces">Namespaces of its own assemblies of which every public type is meant for lambdas</param>
/// <param name="Types">Types of its own assemblies a lambda may use, one by one - with their nested types</param>
/// <param name="Claims">What of the assemblies every lambda is compiled with belongs to the capability</param>
/// <param name="Refused">Members of what it allows or claims that a lambda may not use, even granted the capability</param>
/// <param name="Chooses">
/// Where the code of a lambda chooses what it reaches through the capability, what it chooses, for the operator who
/// grants it - a phrase that completes "the lambda's code chooses …": "which servers it connects to and what it sends
/// them". Nothing where what it reaches is fixed
/// </param>
public sealed record CapabilitySurface(
    IReadOnlyList<Assembly> Assemblies,
    IReadOnlyList<string> Namespaces,
    IReadOnlyList<Type> Types,
    CapabilityClaim Claims,
    IReadOnlyList<MemberInfo> Refused,
    string? Chooses = null
)
{

    /// <summary>
    /// The surface of a capability a lambda reaches through its contract
    /// alone, and that claims nothing.
    /// </summary>
    public static CapabilitySurface Contract { get; } = new([], [], [], CapabilityClaim.Nothing, []);

}
