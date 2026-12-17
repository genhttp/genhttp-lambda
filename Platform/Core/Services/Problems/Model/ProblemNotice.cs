using GenHTTP.Lambda.Data.Entities;

namespace GenHTTP.Lambda.Services.Problems.Model;

/// <summary>
/// What a server noticed going wrong, on its way to the problem it is part of.
/// </summary>
/// <remarks>
/// Made by <see cref="ProblemNotices"/>, which keeps the words and the
/// subjects of every kind in one place.
/// </remarks>
/// <param name="Subject">What within its kind it is about, which together with the kind finds the problem</param>
/// <param name="Summary">What went wrong, in a line</param>
/// <param name="LambdaId">The lambda it is about, while there is one</param>
/// <param name="LambdaKey">The public key of the lambda, where it is known as it is noticed - one deleted already</param>
/// <param name="Version">The version of the lambda it is about</param>
public sealed record ProblemNotice(ProblemKind Kind, string Subject, string Summary, ProblemDetails Details,
                                  long? LambdaId = null, string? LambdaKey = null, int? Version = null);
