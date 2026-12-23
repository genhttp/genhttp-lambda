using GenHTTP.Api.Content;

using GenHTTP.Lambda.Infrastructure;
using GenHTTP.Lambda.Services.Agents;

using Microsoft.Extensions.DependencyInjection;

namespace GenHTTP.Lambda.Mcp;

/// <summary>
/// Configures the operator's MCP endpoint, which the host puts in front of
/// the panel: <c>AdminPanel.Create(platform).Add(OperatorMcp.Create(platform))</c>.
/// </summary>
/// <remarks>
/// A concern rather than a handler of its own beside the panel: a layout at
/// <c>/admin</c> would answer <c>/admin</c> with a redirect to <c>/admin/</c>
/// before the panel is asked, where the panel answers it itself. The concern
/// takes the one segment it serves and hands everything else to the panel
/// untouched; neither serves the other's content.
///
/// On an installation without an admin token there is no operator, so there
/// is no endpoint either: <c>/admin/mcp</c> is then not found - as the REST
/// API's operator routes are not - rather than handed on to the panel, which
/// would answer it with a page.
/// </remarks>
public sealed class OperatorMcpBuilder(LambdaPlatform platform) : IConcernBuilder
{

    #region Functionality

    public IConcern Build(IHandler content)
    {
        var options = platform.Options;

        if (!options.Administrable)
        {
            return new OperatorRoute(content, null);
        }

        var services = platform.Services;

        // once, rather than per call: the tools keep nothing of a call's
        var runner = ActivatorUtilities.CreateInstance<OperatorToolRunner>(services);

        var lambdas = ActivatorUtilities.CreateInstance<LambdaOperatorTools>(services, runner);
        var capabilities = ActivatorUtilities.CreateInstance<CapabilityOperatorTools>(services, runner);
        var overview = ActivatorUtilities.CreateInstance<OverviewOperatorTools>(services, runner);
        var security = ActivatorUtilities.CreateInstance<SecurityOperatorTools>(services, runner);
        var problems = ActivatorUtilities.CreateInstance<ProblemOperatorTools>(services, runner);
        var settings = ActivatorUtilities.CreateInstance<SettingsOperatorTools>(services, runner);
        var guide = ActivatorUtilities.CreateInstance<GuideOperatorTools>(services, runner);
        var agent = ActivatorUtilities.CreateInstance<AgentOperatorTools>(services, runner);
        var monitoring = ActivatorUtilities.CreateInstance<MonitoringOperatorTools>(services, runner);

        var files = ActivatorUtilities.CreateInstance<SharedFileTools>(services, runner);

        // the installation's name, logo, colours and fonts, where its host
        // lets the operator give it some - and no tool for it where it does not
        var branding = options.Branding ? ActivatorUtilities.CreateInstance<BrandingTools>(services, runner) : null;

        // what the panel's assistant works with is there from now on
        services.GetRequiredService<IAssistantService>().ToolsServed();

        // the token is checked in front of the tools, as the REST API checks
        // it: 401 without one, 403 with another - and a run of the assistant's
        // is let in by the credential it was issued, for as long as it is on:
        // whose call it is, the last of the chain finds out first
        var endpoint = Concerns.Chain([new OperatorAccessBuilder(options), ServiceConcern.Of<AgentCallerConcern>(services)],
                                      OperatorEndpoint.Create(lambdas, capabilities, overview, security, problems, settings, guide, agent, monitoring, files, branding).Build());

        return new OperatorRoute(content, endpoint);
    }

    #endregion

}
