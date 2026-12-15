namespace GenHTTP.Lambda.Services.UsageReports;

/// <summary>
/// How many lambdas hold each capability: the platform's own by their ids,
/// those the installation adds together.
/// </summary>
/// <remarks>
/// The demos are left out, as everywhere in the report: every installation
/// has the same ones.
/// </remarks>
public sealed record UsageCapabilities(UsageCapability Database, UsageCapability Workspace, UsageCapability Secrets, UsageCapability Connectivity,
                                       UsageCustomCapabilities Custom, UsageCapability? Agent = null);
