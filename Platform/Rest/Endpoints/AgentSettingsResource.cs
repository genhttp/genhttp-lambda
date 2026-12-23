using GenHTTP.Api.Content.Documentation;
using GenHTTP.Api.Protocol;

using GenHTTP.Lambda.Rest.Infrastructure;
using GenHTTP.Lambda.Rest.Model;
using GenHTTP.Lambda.Configuration;
using GenHTTP.Lambda.Infrastructure;
using GenHTTP.Lambda.Services.Agents;

using GenHTTP.Modules.Reflection;
using GenHTTP.Modules.Webservices;

using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Rest;

/// <summary>
/// What the operator decides about the agent, at <c>/admin/agent</c> behind
/// the admin token: whether it builds and changes apps here, which default
/// option values and run limits apply, and what the agent is, its runs and
/// how it was used.
/// </summary>
/// <remarks>
/// The panel's Build agent section calls these. Nothing the agent signs in
/// with is exposed here, of which its system says only the kind.
/// </remarks>
[Tag(ApiDocumentation.BuildAgent)]
[Summary("Whether the agent builds and changes apps on this installation, its default options and run limits - for whoever runs it.")]
[Remarks("""
         The agent behind `/build`, the workspace and the editor's Change section is the installation's agent integration, which
         names its options - such as the model it runs on and its effort - and says what it is, where it sends what, and what it
         does: files a message may come with, files it hands back, the web, questions back. The operator decides which option
         defaults and run limits apply to build and change runs - to app tasks, where supported, and to the runs of the panel's
         assistant each their own - and whether the agent builds and changes apps at all. `GET /system` (`build.offer`) says what the pages need to know about it.
         """)]
public sealed class AgentSettingsResource(IAgentService agents, IAssistantService assistant, LambdaOptions options, ILogger<AgentSettingsResource> logger)
{

    [ResourceMethod]
    [Summary("Reads the settings of the agent")]
    [Remarks("""
             What the operator decided, what the agent is and offers, and what the agent system says of itself - asked as this is
             read, with a few seconds to answer: whether it answers, how many of this installation's runs it works on and how many
             wait, and facts such as what it signs in with.
             """)]
    [return: Summary("The settings of the agent, and how its system is")]
    public async ValueTask<AgentSettingsResponse> Get()
        => AgentSettingsResponse.Of(agents, assistant, options.AgentUrl, await agents.SystemAsync());

    [ResourceMethod(Method.Put)]
    [Summary("Changes the settings of the agent")]
    [Remarks("""
             What is left out stays as it is. Setting an option value to empty clears the override back to the integration default.
             Changes apply to the next run asked for; a run under way goes on as it was asked for.
             """)]
    [Response(ResponseStatus.BadRequest, "An option, value or limit there is none of. Nothing was changed.",
              Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [return: Summary("The settings, as they were saved")]
    public async ValueTask<AgentSettingsResponse> Change(AgentSettingsRequest body)
    {
        var saved = await agents.ChangeSettingsAsync(body.Change());

        logger.AgentSettingsChanged(saved);

        // the agent system is not asked again: what it says of itself did not change
        return AgentSettingsResponse.Of(agents, assistant, options.AgentUrl, null);
    }

    [ResourceMethod("runs")]
    [Summary("Lists the newest runs of the agent")]
    [Remarks("""
             The newest first, while the platform keeps them - a while after they ended: what was asked, on which options, for how
             long and how it ended, the files it came with and handed back, and what it spent where the agent says. For looking into
             a run that went wrong; the prompts are in the log as well. `GET /attachments/{id}` answers with a file. The
             operator's own runs are not among them: they are the conversations of `GET /admin/assistant/conversations`.
             """)]
    [return: Summary("The runs")]
    public async ValueTask<IReadOnlyList<RunListing>> Runs([Summary("How many, at most 100")] int? take = null)
        => await agents.NewestAsync(Math.Clamp(take ?? 20, 1, 100));

    [ResourceMethod("usage")]
    [Summary("Reads how the agent was used")]
    [Remarks("How many runs there were over the days asked for, today included, and how long they worked - in all, and by each value of each option; the runs of the panel's assistant are counted apart, in `operator`. Never what they were about.")]
    [return: Summary("The runs and their time, by option")]
    public async ValueTask<AgentUsageSummary> Usage([Summary("Over how many days, today included: 1 to 30, 30 when left out")] int? days = null)
        => await agents.UsageAsync(Math.Clamp(days ?? 30, 1, 30));

}
