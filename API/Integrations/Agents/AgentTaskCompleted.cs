namespace GenHTTP.Lambda.Api.Agents;

/// <summary>
/// Terminal lifecycle event emitted when an <see cref="IAgentTaskProvider"/> finishes a task.
/// </summary>
/// <remarks>
/// Output elements are omitted from <see cref="ToString"/> so logs cannot leak
/// end-user responses by accident.
/// </remarks>
/// <param name="At">UTC timestamp when the task completed</param>
/// <param name="Outcome">Structured terminal outcome of the task</param>
/// <param name="Elements">Output elements produced by the task (text, structured objects, files)</param>
/// <param name="Detail">Optional sanitized error or refusal detail</param>
/// <param name="Usage">Optional token and cost accounting if reported by the runner</param>
public sealed record AgentTaskCompleted(DateTimeOffset At, AgentTaskOutcome Outcome, IReadOnlyList<AgentTaskElement> Elements,
                                        string? Detail = null, AgentUsage? Usage = null) : AgentTaskEvent(At)
{

    /// <summary>
    /// Leaves output content out, should a record be printed.
    /// </summary>
    public override string ToString() => $"AgentTaskCompleted {{ Outcome = {Outcome}, Elements = {Elements.Count} }}";

}
