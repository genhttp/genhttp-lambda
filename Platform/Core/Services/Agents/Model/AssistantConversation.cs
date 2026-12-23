using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Services.Agents;

[Summary("A conversation of the operator's with the assistant.")]
public sealed record AssistantConversation(
    [Summary("The id of the conversation")]
    string Id,
    [Summary("Its messages and what came of each, the oldest first")]
    IReadOnlyList<AssistantRun> Runs
);
