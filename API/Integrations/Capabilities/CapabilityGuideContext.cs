namespace GenHTTP.Lambda.Api.Capabilities;

/// <summary>
/// What the guide a capability writes may refer to.
/// </summary>
/// <param name="Entry">The file a lambda's top-level code is in, lambda.cs</param>
public sealed record CapabilityGuideContext(string Entry);
