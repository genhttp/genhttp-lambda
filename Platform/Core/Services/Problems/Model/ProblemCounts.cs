namespace GenHTTP.Lambda.Services.Problems.Model;

/// <summary>
/// How many problems there are in each state, of what a listing asked for
/// apart from the state.
/// </summary>
public sealed record ProblemCounts(int Open, int Dismissed, int Resolved);
