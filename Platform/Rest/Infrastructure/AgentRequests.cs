using GenHTTP.Api.Content;
using GenHTTP.Api.Protocol;

using GenHTTP.Lambda.Services.Agents;

namespace GenHTTP.Lambda.Rest.Infrastructure;

/// <summary>
/// What a page asks the agent for, as the requests of the API say it.
/// </summary>
internal static class AgentRequests
{

    /// <summary>
    /// Refuses what only the owner does - a secret's value, switching data
    /// off, deleting the lambda - to a call of a run of the installation's
    /// agent, whatever agent it is: the platform holds the rule, not the
    /// agent's list of tools.
    /// </summary>
    public static void OwnersOnly(IRequest call, string what)
    {
        if (AgentCallerConcern.Of(call) != null)
        {
            throw new ProviderException(ResponseStatus.Forbidden, $"The installation's agent does not {what} - the owner does, in the editor.");
        }
    }

}
