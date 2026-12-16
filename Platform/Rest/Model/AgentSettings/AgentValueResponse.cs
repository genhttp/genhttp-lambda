using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("One value of an option of the agent's.")]
public sealed record AgentValueResponse(
    [Summary("What it is named, as the agent integration names it")]
    string Name,
    [Summary("What the panel calls it")]
    string Label,
    [Summary("A line about it from the agent integration, where it has one")]
    string? Description
);
