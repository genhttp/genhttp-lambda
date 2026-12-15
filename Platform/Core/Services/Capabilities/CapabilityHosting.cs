using GenHTTP.Lambda.Api.Capabilities;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// What the host added to the platform's own capabilities: the builders of
/// its capabilities, and the services they take what they need from.
/// </summary>
/// <param name="Builders">The capabilities of the host, in the order it named them</param>
/// <param name="Services">The host's services, or nothing where it registered none</param>
public sealed record CapabilityHosting(IReadOnlyList<ICapabilityBuilder> Builders, IServiceProvider? Services)
{

    /// <summary>
    /// A host that added nothing.
    /// </summary>
    public static CapabilityHosting None { get; } = new([], null);

}
