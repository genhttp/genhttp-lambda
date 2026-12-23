using GenHTTP.Api.Content.Documentation;

using GenHTTP.Lambda.Services.Agents;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("A message to the assistant.")]
public sealed record AssistantRequest(
    [Summary("What it should do, or the answer to what it asked - at most 8000 characters. May be left out to try again what stopped before it was done")]
    string? Prompt,
    [Summary("The files the message comes with, by the `id` uploading each answered (`POST /admin/assistant/files`)")]
    IReadOnlyList<string>? Attachments = null
)
{

    internal AssistantAsk Ask() => new(Prompt, Attachments);

}
