using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("Dismisses or resolves a problem.")]
public sealed record ProblemDecision(
    [Summary("Why, in the operator's words, up to 500 characters; kept with the problem and shown to the operator only")]
    string? Note = null
);
