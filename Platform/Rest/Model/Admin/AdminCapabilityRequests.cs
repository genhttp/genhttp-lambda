using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("What lambdas asked for, and what the operator decided.")]
public sealed record AdminCapabilityRequests(
    [Summary("The requests waiting for a decision, the longest waiting first")]
    List<AdminCapabilityRequest> Requested,
    [Summary("What was decided - allowed or declined, asked for or not - the newest first, to be looked at again")]
    List<AdminCapabilityRequest> Decided
);
