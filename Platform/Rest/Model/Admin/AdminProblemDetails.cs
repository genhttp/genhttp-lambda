using GenHTTP.Api.Content.Documentation;

using GenHTTP.Lambda.Services.Problems.Model;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("What was last seen of a problem - never code, a secret's value, a file's content or an editor key.")]
public sealed record AdminProblemDetails(
    [Summary("What within its kind it is about: the demo, the job, the capability whose data is left, the secret's name")]
    string? Name,
    [Summary("What was said of it, cut after 1000 characters")]
    string? Message,
    [Summary("What the build said, errors first - at most 50")]
    IReadOnlyList<ProblemDiagnostic> Diagnostics,
    [Summary("How many diagnostics there were beyond those kept")]
    int Omitted
);
