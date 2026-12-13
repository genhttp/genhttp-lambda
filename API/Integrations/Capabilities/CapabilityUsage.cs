namespace GenHTTP.Lambda.Api.Capabilities;

/// <summary>
/// How much a capability keeps for a lambda, or for the copy one of its
/// features works on.
/// </summary>
/// <param name="Used">The bytes it takes</param>
/// <param name="Items">How many things it keeps, in what it counts - files, tables, secrets - where it counts any</param>
public sealed record CapabilityUsage(long Used, long? Items = null);
