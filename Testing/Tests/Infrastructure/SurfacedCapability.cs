using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;

namespace GenHTTP.Lambda.Tests.Infrastructure;

/// <summary>
/// A capability of a host that is nothing but what it is compiled with: its
/// surface, its assemblies, its contract - for what the platform says of a
/// surface that is wrong.
/// </summary>
public sealed class SurfacedCapability(string id, CapabilityCompilation compilation) : ICapability, ICapabilityBuilder
{

    public string Id => id;

    public CapabilityInfo Info { get; } = new("Surfaced", "Nothing but what it is compiled with.");

    public CapabilityCompilation Compilation => compilation;

    public CapabilityExport Export => compilation.Binding != null ? new CapabilityExport([], [], "null!") : CapabilityExport.None;

    public string Guide(CapabilityGuideContext context) => "Nothing.";

    public object? Bind(DataScope scope) => null;

    public ICapability Build(CapabilityContext context) => this;

}
