namespace GenHTTP.Lambda.Capabilities.Agent;

/// <summary>
/// Progress update reported while an agent task is queued or executing.
/// </summary>
/// <param name="State">Current lifecycle state of the task</param>
/// <param name="QueuePosition">Optional 1-based position in the queue when <see cref="State"/> is <see cref="AgentProgressState.Queued"/></param>
public sealed record AgentProgress(AgentProgressState State, int? QueuePosition = null);
