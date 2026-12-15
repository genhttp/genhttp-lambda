namespace GenHTTP.Lambda.Services.UsageReports;

/// <summary>
/// How many lambdas hold one of the platform's own capabilities.
/// </summary>
/// <param name="Granted">May use it, by their tier's rule or the operator's decision</param>
/// <param name="Active">Of those, have it - switched on, for one keeping data</param>
/// <param name="Requested">Asked for it, and wait for the operator</param>
/// <param name="Declined">Were declined it by the operator</param>
public sealed record UsageCapability(int Granted, int Active, int Requested, int Declined);
