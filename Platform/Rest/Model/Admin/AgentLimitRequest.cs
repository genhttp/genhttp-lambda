using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("Sets a per-lambda daily query allowance override for the built-in `agent` capability, or clears it to use the tier's allowance.")]
public sealed record AgentLimitRequest(
    [Summary("Daily agent query allowance for this lambda (`0` = disallowed, up to 1,000,000); omit or null to inherit the tier's allowance")]
    int? QueriesPerDay
);
