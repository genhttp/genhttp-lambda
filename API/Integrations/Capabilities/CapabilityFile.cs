namespace GenHTTP.Lambda.Api.Capabilities;

/// <summary>
/// A source file a project exported from a lambda carries for a capability.
/// </summary>
/// <param name="Path">Where it goes, below <c>Platform/Capabilities/</c> - <c>Orders.cs</c></param>
/// <param name="Content">The file</param>
public sealed record CapabilityFile(string Path, string Content);
