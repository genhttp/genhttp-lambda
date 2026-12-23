using System.ComponentModel.DataAnnotations;

using GenHTTP.Api.Content.Documentation;
using GenHTTP.Api.Protocol;

using GenHTTP.Modules.Mcp;

using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Infrastructure;
using GenHTTP.Lambda.Services.Agents;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Capabilities.Model;
using GenHTTP.Lambda.Services.Meta;
using GenHTTP.Lambda.Services.Meta.Model;

using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Mcp;

/// <summary>
/// What a lambda may use beyond its code: what a capability offers, switching
/// one on, and asking the operator for one.
/// </summary>
/// <remarks>
/// The capabilities themselves describe what they are; the platform says
/// where each stands (<c>read_lambda</c>) and what it would take. Whether a
/// lambda may use one is the operator's or its tier's, never the agent's, so
/// asking is all an agent can do about it - and taking a request back is the
/// owner's, which a run of the installation's agent is refused.
/// </remarks>
internal sealed class CapabilityMcpTools(McpToolRunner runner, ICapabilityService capabilities, ILambdaLookup meta, ILogger<CapabilityMcpTools> logger)
{

    #region Tools

    [Tool("read_capability", Title = "Read what a capability offers", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Summary("What a capability offers and how a lambda uses it - its contract, in Markdown - what each tier allows of it: yes, ask or no - and, where the lambda chooses what it reaches through it, what (chooses). Needs no lambda and no permission: read it to tell whether one fits what the user wants, and what to say asking for it, before request_capability. platform_guide, capabilities lists them; read_lambda says where each stands for a lambda.")]
    public ValueTask<object> ReadCapability(IRequest request, [Summary("Its id, as platform_guide or read_lambda lists it: 'database', 'connectivity', …"), MaxLength(40)] string capability)
        => runner.RecordingAsync(request, "read_capability", null, RunSteps.Of("guide"), _ => ReadAsync(capability, RequestOrigin.Of(request)));

    [Tool("enable_capability", Title = "Switch a capability on", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Summary("Switch on a capability that keeps data, which the lambda needs and may use: 'database' (a database of its own for its records - made empty), 'secrets', 'workspace' (on unless the owner switched it off), or one the installation adds. Do it when what you build needs it. Takes effect from the next request, without a deploy; switching the database on starts the lambda again, so its migrations run. One that keeps no data - 'connectivity' - is used as soon as it is granted. Refused where the lambda may not use it, saying what it takes: request_capability where its tier lets the owner ask. There is no tool to switch one off: that deletes what it held, and is the owner's to do in the editor.")]
    public ValueTask<object> EnableCapability(IRequest request, [Summary(McpToolFields.PrivateKey)] string privateKey,
                                              [Summary("Its id: 'database', 'secrets', 'workspace', or one platform_guide lists."), MaxLength(40)] string capability)
        => runner.RecordingAsync(request, "enable_capability", privateKey, RunSteps.Of("data", data: CapabilityIds.Of(capability)), author => EnableAsync(privateKey, capability, author));

    [Tool("request_capability", Title = "Ask the operator for a capability", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Summary("Ask the operator of the installation for a capability the lambda's tier lets its owner ask for - read_lambda says Requestable - or read where that stands. Without it, code that uses it does not compile. Ask only once the user wants it: tell them what needs permission first. Say what it is for, as its requestHint asks: for connectivity, which servers and why - 'api.stripe.com, to take payments for the shop', not 'HTTP calls'. The operator decides, which takes a while: tell the user it was asked, and build what does not need it meanwhile. withdraw: true takes the request back, or gives up what was allowed - the owner's to do, refused to the installation's own agent. With only privateKey and capability it returns where it stands.")]
    public ValueTask<object> RequestCapability(IRequest request, [Summary(McpToolFields.PrivateKey)] string privateKey,
                                               [Summary("Its id, as read_lambda lists it."), MaxLength(40)] string capability,
                                               [Summary("What it is for, for the operator who decides, as its requestHint asks. Needed to ask; left out, it returns where it stands."), MaxLength(ICapabilityService.MaxPurpose)] string? purpose = null,
                                               [Summary("Take the request back, or give up what was allowed - code that uses it then no longer compiles. Only when the user asks.")] bool withdraw = false)
        => runner.RecordingAsync(request, "request_capability", privateKey, AgentStep.Requested(capability), author => RequestAsync(privateKey, capability, purpose, withdraw, author, AgentCallerConcern.IsAgent(request)));

    #endregion

    #region Functionality

    private ValueTask<ToolOutcome> ReadAsync(string capability, string origin)
    {
        var read = capabilities.Read(capability, origin);

        logger.LogInformation("Read capability {Capability}", read.Capability);

        return ValueTask.FromResult(ToolOutcome.Ok(new
        {
            ok = true,
            capability = read.Capability,
            read.Info.Name,
            read.Info.Summary,
            stateful = read.Stateful,
            enabledByDefault = read.EnabledByDefault,
            // what each tier allows while nothing was decided about a lambda
            tiers = read.Rules.ToDictionary(r => LambdaTierNames.Name(r.Key), r => CapabilityRuleNames.Name(r.Value)),
            requestHint = read.Info.RequestHint,
            // where the lambda chooses what it reaches through it: which servers, what it asks
            chooses = read.Chooses,
            guide = read.Guide
        }));
    }

    private async ValueTask<ToolOutcome> EnableAsync(string privateKey, string capability, VersionAuthor? author)
    {
        var standing = await capabilities.EnableAsync(privateKey, capability, author);

        logger.LogInformation("Enabled capability {Capability} of lambda {Lambda}", standing.Capability, await meta.PublicKeyOfAsync(privateKey));

        return ToolOutcome.Ok(new
        {
            ok = true,
            capability = standing.Capability,
            entry = McpCapabilities.Entry(standing),
            next = standing.Capability switch
            {
                CapabilityIds.Secrets => "Secrets are on. The code reads one with await Secret.ReadAsync(\"NAME\"); tell the user to set its value under Secrets in the editor (Keys and passwords in its simple view), or store one they gave you with set_secret.",
                CapabilityIds.Database => "The database is on. Ship its schema as SQL migrations in resources/migrations/ (V1__Create_items.sql) and apply them with Evolve at the top of lambda.cs - see platform_guide under database, or demo-crud. The code keeps its records with a DbContext of Entity Framework Core on the connection await Database.GetConnectionAsync() opens, awaited; read_database shows what it holds.",
                _ when !standing.Stateful => "It keeps no data: the lambda uses it as it is granted, without switching it on.",
                _ => "On from the lambda's next request, without a deploy."
            }
        });
    }

    /// <summary>
    /// Asks for a capability, takes the request back, or says where it stands.
    /// </summary>
    /// <remarks>
    /// The next step is said for each answer, since the decision is somebody
    /// else's and takes a while: the agent is to tell its user and carry on,
    /// not to wait or ask again.
    /// </remarks>
    private async ValueTask<ToolOutcome> RequestAsync(string privateKey, string capability, string? purpose, bool withdraw, VersionAuthor? author, bool isAgent)
    {
        CapabilityStanding standing;

        if (withdraw)
        {
            if (isAgent)
            {
                return ToolOutcome.Error("Taking a request back, or giving up what the operator allowed, is the owner's to do - in the editor's Capabilities - and the installation's agent may not.");
            }

            standing = await capabilities.WithdrawAsync(privateKey, capability);

            logger.LogInformation("Withdrew capability {Capability} of lambda {Lambda}", standing.Capability, await meta.PublicKeyOfAsync(privateKey));
        }
        else if (purpose != null)
        {
            standing = await capabilities.RequestAsync(privateKey, capability, purpose, author);

            logger.LogInformation("Requested capability {Capability} for lambda {Lambda} state {State}", standing.Capability, await meta.PublicKeyOfAsync(privateKey),
                                  CapabilityStateNames.Name(standing.State));
        }
        else
        {
            standing = (await capabilities.DescribeAsync(privateKey)).FirstOrDefault(s => s.Capability == CapabilityIds.Of(capability))
                    ?? throw LambdaException.NotFound($"There is no capability called '{capability}' for this lambda. read_lambda lists them.");

            logger.LogInformation("Read capability {Capability} of lambda {Lambda}", standing.Capability, await meta.PublicKeyOfAsync(privateKey));
        }

        return ToolOutcome.Ok(new
        {
            ok = true,
            capability = standing.Capability,
            entry = McpCapabilities.Entry(standing),
            next = standing.State switch
            {
                CapabilityState.Active or CapabilityState.Available when withdraw
                    => "Given up, but its tier allows it: the lambda may still use it.",
                CapabilityState.Active => "The lambda may use it: deploy what uses it." + (standing.Status == CapabilityGrantStatus.Allowed ? " The operator allowed it." : ""),
                CapabilityState.Available => $"The lambda may use it once it is switched on: enable_capability '{standing.Capability}'.",
                CapabilityState.Pending => "Asked. The operator of the installation decides, which may take a while, and nothing tells you when: tell the user it waits for the operator, who reads what you said it is for. Meanwhile build what does not need it; once read_lambda says it is Active, deploy what does.",
                CapabilityState.Denied => "The operator declined it" + (standing.Note != null ? $": \"{standing.Note}\"" : ".") + " Tell the user, and build without it; ask again only if the user wants to, with what the operator would need to know.",
                CapabilityState.Requestable => $"Nothing is asked for: code that uses it does not compile. request_capability with purpose asks for it{Hint(standing)}.",
                _ => "Lambdas of this tier cannot have it. Tell the user what it would take: the operator assigns tiers."
            }
        });
    }

    private static string Hint(CapabilityStanding standing)
        => standing.Info.RequestHint is { Length: > 0 } hint ? $" - say {char.ToLowerInvariant(hint[0])}{hint[1..].TrimEnd('.')}" : string.Empty;

    #endregion

}
