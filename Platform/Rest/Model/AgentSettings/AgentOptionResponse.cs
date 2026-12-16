using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("One option of the agent's - such as the model it runs on - with the values the integration offers and its default.")]
public sealed record AgentOptionResponse(
    [Summary("What it is called, as the agent integration names it")]
    string Name,
    [Summary("What the panel calls it")]
    string Label,
    [Summary("Every value the agent offers, in display order")]
    IReadOnlyList<AgentValueResponse> Values,
    [Summary("The integration's own default value for build and change runs")]
    string Default
);
