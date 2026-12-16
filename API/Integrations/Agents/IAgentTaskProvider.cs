namespace GenHTTP.Lambda.Api.Agents;

/// <summary>
/// Executes standalone AI tasks on behalf of deployed lambdas, isolated from
/// platform tools, credentials, and external networks.
/// </summary>
/// <remarks>
/// Exposed as an optional composable role on <see cref="IAgentProvider.Tasks"/>
/// so integrations that only build and change apps remain unaffected, and future
/// internal roles can follow the same pattern.
///
/// Unlike interactive build runs, app tasks carry end-user data: implementations
/// must never log or retain prompts, system prompts, attachments, or outputs.
/// </remarks>
public interface IAgentTaskProvider
{

    /// <summary>
    /// Task-specific capabilities and limits declared by this provider.
    /// Provider-level options and privacy disclosure come from
    /// <see cref="IAgentProvider.Capabilities"/> without duplication.
    /// </summary>
    AgentTaskCapabilities TaskCapabilities { get; }

    /// <summary>
    /// Runs a single task to completion, streaming lifecycle events and ending
    /// with an <see cref="AgentTaskCompleted"/> event.
    /// </summary>
    /// <remarks>
    /// Cancelling <paramref name="cancellation"/> must promptly cancel the queued
    /// or running task on the agent system and release its concurrency slot.
    /// </remarks>
    IAsyncEnumerable<AgentTaskEvent> ExecuteTaskAsync(AgentTaskRequest request, CancellationToken cancellation = default);

}
