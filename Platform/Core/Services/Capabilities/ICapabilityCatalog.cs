using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Services.Deployment.Model;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// The capabilities installed: the platform's own and those its host added.
/// </summary>
/// <remarks>
/// Only what is installed, built once as the platform starts - what was
/// decided about them is <see cref="ICapabilityService"/>'s. Compiling and
/// starting a lambda take this, so it depends on nothing that compiles.
/// </remarks>
public interface ICapabilityCatalog
{

    /// <summary>
    /// Every capability there is, the platform's own first, in the order they
    /// are shown.
    /// </summary>
    IReadOnlyList<ICapability> Installed { get; }

    /// <summary>
    /// The capabilities installed as a project exported from a lambda has
    /// them, in the same order: what the clone of a lambda carries all of,
    /// and its download those its code uses.
    /// </summary>
    /// <remarks>
    /// Made each time it is asked for, so what a project carries is read as
    /// it is packed and let go of after.
    /// </remarks>
    IReadOnlyList<ExportedCapability> Exports { get; }

    /// <summary>
    /// The capability of the given id, or nothing where there is none - one a
    /// host had and removed, say.
    /// </summary>
    ICapability? Find(string? id);

    /// <summary>
    /// The capability of the given id, or a refusal naming the ones there are.
    /// </summary>
    ICapability Require(string? id);

    /// <summary>
    /// What a lambda is told calling a capability its owner switched off: why,
    /// and how to switch it on.
    /// </summary>
    string SwitchedOffReason(ICapability capability);

}
