using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Meta;
using GenHTTP.Lambda.Services.Problems.Model;

namespace GenHTTP.Lambda.Services.Problems;

/// <summary>
/// Reads which problems the operator asks for, as the panel's API and the
/// operator's MCP endpoint are asked alike.
/// </summary>
public static class ProblemQueries
{

    /// <summary>
    /// The problems of a state, a kind and a lambda, each by its name - left
    /// out, or <c>all</c> for the state, to take them all.
    /// </summary>
    /// <exception cref="LambdaException">There is no such state or kind</exception>
    public static ProblemQuery Parse(string? state, string? kind, string? lambda)
    {
        ProblemState? wantedState = null;

        if (!string.IsNullOrWhiteSpace(state) && !string.Equals(state.Trim(), "all", StringComparison.OrdinalIgnoreCase))
        {
            if (!ProblemStateNames.TryRead(state, out var known))
            {
                throw LambdaException.Invalid($"A problem is open, dismissed or resolved, not '{state}'.");
            }

            wantedState = known;
        }

        ProblemKind? wantedKind = null;

        if (!string.IsNullOrWhiteSpace(kind))
        {
            if (!ProblemKindNames.TryRead(kind, out var known))
            {
                throw LambdaException.Invalid($"There is no kind of problem called '{kind}': it is one of {string.Join(", ", Enum.GetValues<ProblemKind>().Select(ProblemKindNames.Name))}.");
            }

            wantedKind = known;
        }

        return new ProblemQuery(wantedState, wantedKind, string.IsNullOrWhiteSpace(lambda) ? null : lambda.Trim());
    }

}
