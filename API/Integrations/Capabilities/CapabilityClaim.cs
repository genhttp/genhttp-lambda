using System.Reflection;

namespace GenHTTP.Lambda.Api.Capabilities;

/// <summary>
/// What of the assemblies every lambda is compiled with belongs to a
/// capability: refused to a lambda that is not granted it.
/// </summary>
/// <remarks>
/// For what a lambda could otherwise reach without the capability: a mail
/// client of .NET that connects to other servers, a reader of XML that
/// fetches what an address names, the types of a contract in an assembly of
/// contracts every lambda has. Granted the capability, a lambda uses what it
/// claims as the platform allows anything else - a claim never allows what
/// the platform refuses.
/// </remarks>
/// <param name="Namespaces">Namespaces every type of which is the capability's</param>
/// <param name="Types">Types that are the capability's, with their members and nested types</param>
/// <param name="Members">Members that are the capability's - an overload, a constructor, an accessor - where their type is not</param>
public sealed record CapabilityClaim(
    IReadOnlyList<string> Namespaces,
    IReadOnlyList<Type> Types,
    IReadOnlyList<MemberInfo> Members
)
{

    /// <summary>
    /// A claim on nothing.
    /// </summary>
    public static CapabilityClaim Nothing { get; } = new([], [], []);

}
