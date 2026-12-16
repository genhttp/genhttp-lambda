namespace GenHTTP.Lambda.Api.Agents;

/// <summary>
/// Emitted when a running task pauses temporarily while waiting on the model
/// service (for example due to rate limits or provider overload).
/// </summary>
/// <param name="At">UTC timestamp when the wait began</param>
/// <param name="Reason">Why the task is waiting</param>
/// <param name="Until">Optional UTC time when execution is expected to resume</param>
/// <param name="Detail">Optional sanitized diagnostic detail</param>
public sealed record AgentTaskWaiting(DateTimeOffset At, AgentWaitReason Reason, DateTimeOffset? Until = null, string? Detail = null)
    : AgentTaskEvent(At);
