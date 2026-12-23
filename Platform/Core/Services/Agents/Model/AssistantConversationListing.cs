using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Services.Agents;

[Summary("A conversation with the assistant, as the panel lists it.")]
public sealed record AssistantConversationListing(
    [Summary("The id of the conversation")]
    string Id,
    [Summary("What it began with, cut to a line")]
    string Title,
    [Summary("How many messages the platform still keeps of it")]
    int Messages,
    [Summary("When the last one was sent")]
    DateTime Updated,
    [Summary("How the last one stands: `queued`, `running`, `done`, `failed` or `cancelled`")]
    string State,
    [Summary("Whether it waits for an answer")]
    bool Asked
);
