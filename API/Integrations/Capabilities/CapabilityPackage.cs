namespace GenHTTP.Lambda.Api.Capabilities;

/// <summary>
/// A package a project exported from a lambda references for a capability.
/// </summary>
/// <param name="Id">Its id on the feed</param>
/// <param name="Version">The version referenced</param>
/// <param name="LocalOnly">
/// Whether only the project needs it, to run the capability without the platform, while the code of the lambda
/// never names it
/// </param>
public sealed record CapabilityPackage(string Id, string Version, bool LocalOnly = false);
