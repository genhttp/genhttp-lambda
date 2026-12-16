using GenHTTP.Api.Content.Documentation;

using GenHTTP.Lambda.Services.Capabilities.Model;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("Daily query allowance and current UTC-day usage for a quota-governed capability such as `agent`.")]
public sealed record CapabilityQuotaResponse(
    [Summary("Queries spent in the current UTC calendar day")]
    int Used,
    [Summary("Effective daily query limit (`0` = disallowed, absent = unlimited)")]
    int? Limit,
    [Summary("UTC timestamp when the current day's counter resets (next 00:00 UTC)")]
    DateTime ResetsAt,
    [Summary("Whether the effective limit comes from a per-lambda operator override rather than the tier default")]
    bool Own
)
{

    public static CapabilityQuotaResponse Of(CapabilityQuota quota)
        => new(quota.Used, quota.Limit, quota.ResetsAt, quota.Own);

}
