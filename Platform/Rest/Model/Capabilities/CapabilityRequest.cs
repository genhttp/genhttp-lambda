using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("Asks the operator for a capability of a lambda.")]
public sealed record CapabilityRequest(
    [Summary("What it is for, for the operator who decides, as the capability's `requestHint` asks - for connectivity, which servers and why: `api.open-meteo.com, for the forecast on the front page`. Required, up to 1000 characters.")]
    string? Purpose
);
