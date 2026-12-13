using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("The operator's decision about a lambda's capability.")]
public sealed record CapabilityDecision(
    [Summary("`true` allows it, asked for or not; `false` declines the request, or takes back what was allowed - its tier's allowing included")]
    bool Allow,
    [Summary("What to tell the owner about it, up to 500 characters - they read it in their editor as it is written")]
    string? Note = null,
    [Summary("Allowing, the room the lambda's data may take from now on - its database and its workspace together, in bytes, at least 4096; absent leaves it as it is (`PUT /admin/lambdas/{publicKey}/data-limit` changes it alone)")]
    long? DataBytes = null
);
