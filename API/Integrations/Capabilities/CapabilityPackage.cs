namespace GenHTTP.Lambda.Api.Capabilities;

/// <summary>
/// A package a project exported from a lambda references for a capability.
/// </summary>
/// <remarks>
/// Referenced as any other package of the project, whether the code of the
/// lambda names what it holds or only the stand-in the project carries does.
/// </remarks>
/// <param name="Id">Its id on the feed</param>
/// <param name="Version">The version referenced</param>
public sealed record CapabilityPackage(string Id, string Version);
