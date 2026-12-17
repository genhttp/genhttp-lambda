using GenHTTP.Lambda.Data.Entities;

namespace GenHTTP.Lambda.Services.Problems.Model;

/// <summary>
/// Something that keeps going wrong on the installation, as it stands.
/// </summary>
/// <remarks>
/// What it says - its kind, the lambda, a line and the details - is what an
/// owner could be shown of their own lambda one day; what is the operator's
/// alone is its <see cref="Trail"/>.
/// </remarks>
/// <param name="Summary">What went wrong, in a line</param>
/// <param name="Occurrences">How often a server saw it</param>
public sealed record Problem(long Id, ProblemKind Kind, ProblemState State, ProblemLambda? Lambda, string Summary, ProblemDetails Details,
                            DateTime FirstSeen, DateTime LastSeen, long Occurrences, ProblemTrail Trail);
