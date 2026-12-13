using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("The room the operator gives one lambda's data.")]
public sealed record DataLimitRequest(
    [Summary("Its database and its workspace together, in bytes - at least 4096; absent, or null, gives it its tier's again")]
    long? Bytes = null
);
