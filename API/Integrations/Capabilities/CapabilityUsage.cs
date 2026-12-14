namespace GenHTTP.Lambda.Api.Capabilities;

/// <summary>
/// How much a capability keeps for a lambda, or for the copy one of its
/// features works on - and how much it may keep, where it is held to that.
/// </summary>
/// <remarks>
/// What the owner, an agent and the operator read about it, alike for every
/// capability keeping data: the platform's own say it as a capability of the
/// host's does.
/// </remarks>
/// <param name="Used">The bytes it takes</param>
/// <param name="Items">How many things it keeps, in what it counts - files, tables, secrets - where it counts any</param>
/// <param name="Room">The most bytes it may take, where it is held to a size - the room of the lambda's data that what else keeps data leaves it</param>
/// <param name="MaxItems">The most things it may keep, where it is held to a number</param>
public sealed record CapabilityUsage(long Used, long? Items = null, long? Room = null, long? MaxItems = null);
