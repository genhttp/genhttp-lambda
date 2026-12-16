namespace GenHTTP.Lambda.Services.Capabilities.Model;

/// <summary>
/// Daily query allowance and current UTC-day consumption for a quota-governed
/// capability such as <c>agent</c>.
/// </summary>
/// <param name="Used">Queries spent in the current UTC calendar day</param>
/// <param name="Limit">Effective daily limit (<c>0</c> = disallowed, <c>null</c> = unlimited)</param>
/// <param name="ResetsAt">UTC timestamp when the current day's counter resets (next 00:00 UTC)</param>
/// <param name="Own">Whether the effective limit comes from a per-lambda operator override rather than the tier default</param>
public sealed record CapabilityQuota(int Used, int? Limit, DateTime ResetsAt, bool Own);
