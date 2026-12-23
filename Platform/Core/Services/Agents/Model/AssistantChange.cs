using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Services.Agents;

/// <remarks>
/// From what the services recorded as they did it, never from what the
/// assistant said of itself: what an operator checks a run over many lambdas
/// against.
/// </remarks>
[Summary("What a run of the assistant changed of one lambda, by the platform's records.")]
public sealed record AssistantChange(
    [Summary("The lambda, by its public key")]
    string Lambda,
    [Summary("Whether the run created it")]
    bool Created,
    [Summary("The newest version it saved")]
    int? Saved,
    [Summary("The version it put online last")]
    int? Online,
    [Summary("The drafts it wrote and left open, by name")]
    IReadOnlyList<string> Drafts,
    [Summary("What else it switched on or asked for: a capability by its id - `requested:` before one that waits for the operator -, `analytics`, `source`, `showcase`, `view` or `files`")]
    IReadOnlyList<string> Settings
);
