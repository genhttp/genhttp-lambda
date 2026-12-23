using GenHTTP.Api.Content;
using GenHTTP.Api.Protocol;

using GenHTTP.Lambda.Services.Meta.Model;

using GenHTTP.Modules.DependencyInjection;

namespace GenHTTP.Lambda.Services.Agents;

/// <summary>
/// Finds out, as a call comes in, whether it belongs to a run of the
/// installation's agent - by the credential the run's calls carry - and
/// keeps who it is on the request for whatever the call does.
/// </summary>
/// <remarks>
/// <para>
/// Put in front of every door an agent uses - the REST API, MCP, git - so
/// the agent is a client like any other, and what it does is recorded
/// whichever door it took (see <see cref="IAgentJournal"/>). A call without
/// the header is the owner; one carrying a valid active credential is both
/// recorded as that run and held to the agent's restrictions. A call carrying
/// the header with an empty, unknown, or expired value records no writer
/// (cannot spoof attribution) and fails closed at every owner-only door - and
/// one of a run of the operator's that is over is refused here, whatever it
/// asks for (<see cref="AgentCaller.Revoked"/>).
/// </para>
/// <para>
/// Read here rather than where the call is handled: GenHTTP lets go of the
/// headers once a body is bound.
/// </para>
/// </remarks>
public sealed class AgentCallerConcern(IAgentService agents) : IDependentConcern
{
    private const string AuthorKey = "lambda.author";

    private const string ClaimedKey = "lambda.agent";

    public async ValueTask<IResponse?> HandleAsync(IHandler content, IRequest request)
    {
        if (request.Header.Headers.ContainsKey(IAgentService.CredentialHeader))
        {
            request.Properties[ClaimedKey] = true;

            if (request.Header.Headers.GetEntry(IAgentService.CredentialHeader) is { Length: > 0 } credential)
            {
                var caller = await agents.CallerOfAsync(credential);

                if (caller.Revoked)
                {
                    throw new ProviderException(ResponseStatus.Forbidden, "The run this credential was issued for is over.");
                }

                if (caller.Author is { } author)
                {
                    request.Properties[AuthorKey] = author;
                }
            }
        }

        return await content.HandleAsync(request);
    }

    /// <summary>
    /// Who a call is, as this concern found it: a verified active run of the
    /// agent, or nobody known.
    /// </summary>
    public static VersionAuthor? Of(IRequest request) => request.Properties.TryGet<VersionAuthor>(AuthorKey, out var author) ? author : null;

    /// <summary>
    /// Whether the call carried the agent credential header at all - valid,
    /// empty, unknown, or expired - so owner-only doors fail closed.
    /// </summary>
    public static bool IsAgent(IRequest request) => request.Properties.TryGet<bool>(ClaimedKey, out var claimed) && claimed;

}
