namespace GenHTTP.Lambda.Services.Operator.Model;

/// <summary>
/// What waits for the operator's attention on the installation.
/// </summary>
/// <param name="RequestsWaiting">How many lambdas asked for a capability and wait for a decision</param>
/// <param name="RequestsWaitingSince">Since when the request waiting the longest waits</param>
public sealed record OperatorAttention(int RequestsWaiting, DateTime? RequestsWaitingSince, int AddressBlocks,
                                       bool CallerBlocked, bool UsageReportEnabled, string? UsageReportFailure);
