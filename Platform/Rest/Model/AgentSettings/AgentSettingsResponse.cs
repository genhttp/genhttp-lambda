using GenHTTP.Api.Content.Documentation;

using GenHTTP.Lambda.Api.Agents;
using GenHTTP.Lambda.Services.Agents;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("What the operator decided about the agent, what the agent is and offers, and what its system says of itself.")]
public sealed record AgentSettingsResponse(
    [Summary("Whether the workspace on /build builds new apps, where there is an agent")]
    bool Builds,
    [Summary("Whether owners may ask the agent about their apps - in the workspace and the Change section of the editor - where there is an agent")]
    bool Changes,
    [Summary("How many builds and messages one address may ask for in a day - a limit, set with `PUT /admin/limits`")]
    int PerDay,
    [Summary("Where the runner of the platform's own agent listens (`LAMBDA_AGENT_URL`), where the installation names one")]
    string? Url,
    [Summary("What the agent system says of itself, asked as this was read; absent without an agent, and in the answer to a change")]
    AgentSystem? Runner,
    [Summary("Every option of the agent's, with the values it offers and its integration default")]
    IReadOnlyList<AgentOptionResponse>? Options = null,
    [Summary("Operator-selected default options for build and change runs; omitted entries use the integration's defaults")]
    IReadOnlyDictionary<string, string>? Defaults = null,
    [Summary("What a build or change run may take, as the operator set it")]
    AgentLimitsModel? Limits = null,
    [Summary("Which limits the agent holds a build or change run to, and to what by default")]
    AgentLimitSupportResponse? LimitSupport = null,
    [Summary("What the agent is, where it sends what, and what it does; absent without an agent")]
    AgentDescriptionResponse? Agent = null,
    [Summary("App-task capabilities of the agent integration for deployed lambdas; absent where app tasks are unsupported")]
    AgentTaskSupportResponse? TaskSupport = null,
    [Summary("Operator-selected default options for app tasks; empty entries use the integration's task defaults")]
    IReadOnlyDictionary<string, string>? TaskOptions = null,
    [Summary("Operator-selected maximum timeout (seconds) and turns for app tasks; absent entries use the integration's task defaults")]
    AgentLimitsModel? TaskLimits = null,
    [Summary("Whether the panel has an assistant: the agent takes runs for the operator. Nothing switches it on or off")]
    bool Assistant = false,
    [Summary("Operator-selected options for the runs of the assistant; omitted entries use the integration's defaults, not those of builds")]
    IReadOnlyDictionary<string, string>? OperatorOptions = null,
    [Summary("What a run of the assistant may take, as the operator set it")]
    AgentLimitsModel? OperatorLimits = null
)
{

    public static AgentSettingsResponse Of(IAgentService agents, IAssistantService assistant, string? url, AgentSystem? runner)
    {
        var settings = agents.GetSettings();
        var capabilities = agents.Capabilities;

        var options = (capabilities?.Options ?? [])
                      .Select(o => new AgentOptionResponse(o.Name, o.Label,
                                                           [.. o.Values.Select(v => new AgentValueResponse(v.Name, v.Label, v.Description))],
                                                           o.Default))
                      .ToList();

        var taskCaps = agents.TaskCapabilities;

        return new AgentSettingsResponse(
            settings.Builds,
            settings.Changes,
            agents.PerDay,
            url,
            runner,
            options,
            settings.Defaults,
            new AgentLimitsModel(settings.Limits.Seconds, settings.Limits.Steps),
            capabilities is { Limits: var support }
                ? new AgentLimitSupportResponse(support.Time, support.Steps, Seconds(support.Default.Time), support.Default.Steps)
                : null,
            capabilities is { } known ? Describe(known) : null,
            taskCaps != null
                ? new AgentTaskSupportResponse(true, new AgentLimitSupportResponse(taskCaps.Limits.Time, taskCaps.Limits.Steps, Seconds(taskCaps.Limits.Default.Time), taskCaps.Limits.Default.Steps), taskCaps.DefaultOptions)
                : null,
            taskCaps != null ? settings.EffectiveTaskOptions : null,
            taskCaps != null ? new AgentLimitsModel(settings.EffectiveTaskLimits.Seconds, settings.EffectiveTaskLimits.Steps) : null,
            assistant.Available,
            settings.EffectiveOperatorOptions,
            new AgentLimitsModel(settings.EffectiveOperatorLimits.Seconds, settings.EffectiveOperatorLimits.Steps)
        );
    }

    private static AgentDescriptionResponse Describe(AgentCapabilities capabilities)
        => new(capabilities.Disclosure.Agent, capabilities.Disclosure.Vendor,
               [.. capabilities.Disclosure.Destinations.Select(d => new AgentDestinationResponse(d.Name, d.Address, d.What))],
               AgentWebScopeNames.Name(capabilities.Web.Reads),
               capabilities.Web.Searches, capabilities.Web.Policy, capabilities.Attachments?.MediaTypes, capabilities.ReturnsFiles, capabilities.Asks,
               capabilities.Cancels);

    private static int? Seconds(TimeSpan? time) => time is { } value ? (int)value.TotalSeconds : null;

}
