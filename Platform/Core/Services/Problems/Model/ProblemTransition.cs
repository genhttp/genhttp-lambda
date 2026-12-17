using GenHTTP.Lambda.Data.Entities;

namespace GenHTTP.Lambda.Services.Problems.Model;

/// <summary>
/// A problem that changed its state, as an observer is told of it.
/// </summary>
/// <param name="Problem">The problem as it is now</param>
/// <param name="From">What it was before; nothing for one that was just opened</param>
public sealed record ProblemTransition(Problem Problem, ProblemState? From)
{

    public bool Opened => From == null && Problem.State == ProblemState.Open;

    public bool Dismissed => From == ProblemState.Open && Problem.State == ProblemState.Dismissed;

    public bool Resolved => From != ProblemState.Resolved && Problem.State == ProblemState.Resolved;

}
