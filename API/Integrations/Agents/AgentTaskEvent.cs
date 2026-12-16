namespace GenHTTP.Lambda.Api.Agents;

/// <summary>
/// Base type for lifecycle events streamed by <see cref="IAgentTaskProvider.ExecuteTaskAsync"/>.
/// </summary>
/// <param name="At">UTC timestamp when the event occurred</param>
public abstract record AgentTaskEvent(DateTimeOffset At);
