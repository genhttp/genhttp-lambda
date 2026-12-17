namespace GenHTTP.Lambda.Services.Problems.Model;

/// <summary>
/// The lambda a problem is about.
/// </summary>
/// <param name="Id">The lambda while it is there; nothing once it was deleted</param>
/// <param name="PublicKey">Its public key as it was last seen, kept after it is gone</param>
/// <param name="Version">The version it is about, where it is about one</param>
public sealed record ProblemLambda(long? Id, string PublicKey, int? Version);
