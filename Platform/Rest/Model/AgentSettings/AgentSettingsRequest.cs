using GenHTTP.Api.Content.Documentation;

using GenHTTP.Lambda.Services.Agents;

namespace GenHTTP.Lambda.Rest.Model;

/// <remarks>
/// What is left out stays as it is, so a script that only switches building
/// off does not have to repeat the options or limits.
/// </remarks>
[Summary("What the operator decides about the agent. What is left out stays as it is.")]
public sealed record AgentSettingsRequest(
    [Summary("Whether the workspace on /build builds new apps")]
    bool? Builds = null,
    [Summary("Whether owners may ask the agent about their apps")]
    bool? Changes = null,
    [Summary("Optional default provider options for build and change runs (empty string clears an override back to the integration default)")]
    IReadOnlyDictionary<string, string?>? Defaults = null,
    [Summary("What a build or change run may take, where the agent holds runs to limits - replacing what was set")]
    AgentLimitsModel? Limits = null,
    [Summary("Optional default provider options for app tasks (empty string clears an override back to the integration default)")]
    IReadOnlyDictionary<string, string?>? TaskOptions = null,
    [Summary("Optional maximum timeout (seconds) and turns for app tasks - replacing what was set")]
    AgentLimitsModel? TaskLimits = null,
    [Summary("Optional provider options for the runs of the panel's assistant (empty string clears an override back to the integration default)")]
    IReadOnlyDictionary<string, string?>? OperatorOptions = null,
    [Summary("What a run of the panel's assistant may take - replacing what was set; zero of either is no limit")]
    AgentLimitsModel? OperatorLimits = null
)
{

    /// <summary>
    /// The change this asks for, by the names of the agent's options.
    /// </summary>
    public AgentSettingsChange Change()
        => new(
            Builds,
            Changes,
            Defaults,
            Limits is { } limits ? new LimitSetting(limits.Seconds, limits.Steps) : null,
            TaskOptions,
            TaskLimits is { } taskLimits ? new LimitSetting(taskLimits.Seconds, taskLimits.Steps) : null,
            OperatorOptions,
            OperatorLimits is { } own ? new LimitSetting(own.Seconds, own.Steps) : null
        );

}
