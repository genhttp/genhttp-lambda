using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("How many problems there are in each state.")]
public sealed record AdminProblemCounts(
    [Summary("Waiting for the operator")]
    int Open,
    [Summary("Silenced while their cause lasts")]
    int Dismissed,
    [Summary("Over, kept for 30 days")]
    int Resolved
);
