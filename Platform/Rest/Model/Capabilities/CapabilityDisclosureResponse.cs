using GenHTTP.Api.Content.Documentation;

using GenHTTP.Lambda.Api.Agents;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("Provider disclosure explaining which agent system backs this capability and where task data is sent.")]
public sealed record CapabilityDisclosureResponse(
    [Summary("Name of the agent system")]
    string Agent,
    [Summary("Provider or vendor running the models, if disclosed")]
    string? Vendor,
    [Summary("Destinations that receive task prompts and input attachments")]
    IReadOnlyList<AgentDestinationResponse> Destinations
)
{

    public static CapabilityDisclosureResponse Of(AgentDisclosure disclosure)
        => new(disclosure.Agent, disclosure.Vendor,
               [.. disclosure.Destinations.Select(d => new AgentDestinationResponse(d.Name, d.Address, d.What))]);

}
