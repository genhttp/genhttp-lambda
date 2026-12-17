using GenHTTP.Lambda.Data.Entities;

namespace GenHTTP.Lambda.Services.Problems.Model;

/// <summary>
/// What of the problems waits for the operator, for the dashboard and the
/// mark beside the section.
/// </summary>
/// <param name="Open">How many are open</param>
/// <param name="Lambdas">The public keys of the lambdas the newest open ones are about, a few</param>
/// <param name="Kinds">Of which kinds the open ones are, each once, the kind of the newest first</param>
public sealed record ProblemAttention(int Open, IReadOnlyList<string> Lambdas, IReadOnlyList<ProblemKind> Kinds)
{

    public static ProblemAttention None { get; } = new(0, [], []);

}
