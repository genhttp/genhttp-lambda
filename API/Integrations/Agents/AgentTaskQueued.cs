namespace GenHTTP.Lambda.Api.Agents;

/// <summary>
/// Emitted when a task is waiting in the agent runner's queue for a free slot.
/// </summary>
/// <param name="At">UTC timestamp when the event occurred</param>
/// <param name="Position">Optional 1-based position in the task queue</param>
public sealed record AgentTaskQueued(DateTimeOffset At, int? Position = null) : AgentTaskEvent(At);
