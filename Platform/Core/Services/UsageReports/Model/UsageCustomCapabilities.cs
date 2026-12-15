namespace GenHTTP.Lambda.Services.UsageReports;

/// <summary>
/// The capabilities an installation adds of its own, together - never by
/// name, which says what the installation runs.
/// </summary>
/// <param name="Installed">How many it adds</param>
/// <param name="Granted">How many lambdas may use one of them, at least</param>
/// <param name="Active">How many have one, at least</param>
/// <param name="Requested">How many asked for one, at least, and wait</param>
public sealed record UsageCustomCapabilities(int Installed, int Granted, int Active, int Requested);
