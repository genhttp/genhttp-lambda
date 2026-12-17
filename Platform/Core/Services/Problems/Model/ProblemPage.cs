namespace GenHTTP.Lambda.Services.Problems.Model;

/// <summary>
/// A page of problems, the one seen last first.
/// </summary>
/// <param name="Matched">How many there are of what was asked for, across every page</param>
/// <param name="Counts">How many there are in each state, of the kind and lambda asked for</param>
public sealed record ProblemPage(IReadOnlyList<Problem> Problems, int Matched, ProblemCounts Counts);
