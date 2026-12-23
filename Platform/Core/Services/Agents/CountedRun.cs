using GenHTTP.Lambda.Data.Entities;

namespace GenHTTP.Lambda.Services.Agents;

/// <summary>
/// What is read of a run to count it by: no prompt, nothing anybody wrote.
/// </summary>
public readonly record struct CountedRun(string Options, AgentRunKind Kind, DateTime? Started, DateTime? Ended, long? InputTokens, long? OutputTokens);
