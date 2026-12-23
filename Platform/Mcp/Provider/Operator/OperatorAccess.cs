using GenHTTP.Api.Content;
using GenHTTP.Api.Infrastructure;
using GenHTTP.Api.Protocol;

using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Agents;

namespace GenHTTP.Lambda.Mcp;

/// <summary>
/// Who gets to the operator's tools: whoever holds the admin token, and a run
/// of the panel's assistant for as long as it is under way.
/// </summary>
/// <remarks>
/// The assistant is not handed the token, which would outlive the run in
/// whatever it wrote down. Its calls carry the credential of their run
/// (<see cref="IAgentService.CredentialHeader"/>), which
/// <see cref="AgentCallerConcern"/> in front of this looks up in the records on
/// every call - so it is over the moment the run is, on every server. A call
/// that carries one is judged by it alone: the credential of a build, or of
/// nothing, does not get in, whatever else it sends.
/// </remarks>
/// <param name="guarded">The tools, behind the admin token</param>
/// <param name="content">The tools</param>
internal sealed class OperatorAccess(IHandler guarded, IHandler content) : IConcern
{

    public IHandler Content => content;

    public ValueTask PrepareAsync(IServer server) => guarded.PrepareAsync(server);

    public ValueTask<IResponse?> HandleAsync(IRequest request)
    {
        if (!AgentCallerConcern.IsAgent(request))
        {
            return guarded.HandleAsync(request);
        }

        return AgentCallerConcern.Of(request) is { Writer: VersionWriter.Assistant }
            ? content.HandleAsync(request)
            : throw new ProviderException(ResponseStatus.Forbidden, "This run does not work for the operator.");
    }

}
