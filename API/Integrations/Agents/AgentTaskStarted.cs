namespace GenHTTP.Lambda.Api.Agents;

/// <summary>
/// Emitted once a task acquires a concurrency slot and begins executing.
/// </summary>
/// <param name="At">UTC timestamp when execution began</param>
public sealed record AgentTaskStarted(DateTimeOffset At) : AgentTaskEvent(At);
