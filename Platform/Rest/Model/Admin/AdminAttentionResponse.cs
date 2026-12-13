using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("What waits for the operator.")]
public sealed record AdminAttentionResponse(
    [Summary("How many lambdas asked for a capability - connecting to other servers, say - and wait for a decision (`GET /admin/capabilities/requests`)")]
    int RequestsWaiting,
    [Summary("Since when the request waiting longest waits; absent while none waits")]
    DateTime? RequestsWaitingSince,
    [Summary("How many addresses are blocked")]
    int AddressBlocks,
    [Summary("Whether the address this request came from is blocked - only this panel answers it then")]
    bool YouAreBlocked,
    [Summary("Whether the installation sends a usage report")]
    bool UsageReports,
    [Summary("Why the last usage report did not arrive; absent if it did, or none is sent")]
    string? UsageReportFailure
);
