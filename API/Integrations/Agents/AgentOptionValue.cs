namespace GenHTTP.Lambda.Api.Agents;

/// <summary>
/// One value of an option.
/// </summary>
/// <param name="Name">What it is called on the wire and in the settings, kept for good: a run records it, and what it wrote is marked with it</param>
/// <param name="Label">What the pages call it, in English - with a version where it has one</param>
/// <param name="Description">A line about it for the operator, where the label does not say enough</param>
public sealed record AgentOptionValue(string Name, string Label, string? Description = null);
