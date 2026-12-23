using GenHTTP.Api.Content.Documentation;

using GenHTTP.Lambda.Services.Agents;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("A message the assistant took on.")]
public sealed record AssistantStarted(
    [Summary("The conversation it is in: the next message, and following it, name this")]
    string Conversation,
    [Summary("Its run, as it stands")]
    AssistantRun Run
);
