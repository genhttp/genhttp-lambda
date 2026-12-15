using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("App-task execution capabilities of the installation's agent integration, backing the built-in `agent` capability.")]
public sealed record AgentTaskSupportResponse(
    [Summary("Whether the configured agent integration supports app tasks (`IAgentProvider.Tasks != null`)")]
    bool Available,
    [Summary("Which limits the task runner enforces and what defaults apply when unspecified")]
    AgentLimitSupportResponse Limits,
    [Summary("Default provider options used for app tasks when the operator leaves them unspecified")]
    IReadOnlyDictionary<string, string>? DefaultOptions = null
);
