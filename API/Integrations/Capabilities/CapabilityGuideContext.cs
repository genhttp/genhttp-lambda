namespace GenHTTP.Lambda.Api.Capabilities;

/// <summary>
/// What the guide a capability writes may refer to.
/// </summary>
/// <remarks>
/// The guide is read by agents, who call the installation by its address: a
/// capability that is reached from outside a lambda as well - files put in
/// through the API, say - names the address the agent calls.
/// </remarks>
/// <param name="Entry">The file a lambda's top-level code is in, lambda.cs</param>
/// <param name="Home">The address of the installation, ending in a slash</param>
public sealed record CapabilityGuideContext(string Entry, string Home);
