using GenHTTP.Api.Content.Documentation;

using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Problems.Model;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("The problems that wait for the operator.")]
public sealed record AdminProblemAttention(
    [Summary("How many problems are open")]
    int Open,
    [Summary("The public keys of the lambdas the newest open problems are about, three at most")]
    IReadOnlyList<string> Lambdas,
    [Summary("Of which kinds the open problems are, each once, the kind of the newest first")]
    IReadOnlyList<string> Kinds
)
{

    public static AdminProblemAttention Of(ProblemAttention attention)
        => new(attention.Open, attention.Lambdas, [.. attention.Kinds.Select(ProblemKindNames.Name)]);

}
