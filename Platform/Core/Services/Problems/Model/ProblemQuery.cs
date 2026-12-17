using GenHTTP.Lambda.Data.Entities;

namespace GenHTTP.Lambda.Services.Problems.Model;

/// <summary>
/// Which problems to list: of a state, of a kind, of a lambda - each left
/// out to take them all.
/// </summary>
/// <param name="Lambda">The public key of the lambda, as it was last seen</param>
public sealed record ProblemQuery(ProblemState? State = null, ProblemKind? Kind = null, string? Lambda = null);
