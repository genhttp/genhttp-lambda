using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("The lambda a problem is about.")]
public sealed record AdminProblemLambda(
    [Summary("Its public key as it was last seen - kept after it was deleted")]
    string PublicKey,
    [Summary("The version it is about, where it is about one")]
    int? Version,
    [Summary("Whether it was deleted since")]
    bool Deleted
);
