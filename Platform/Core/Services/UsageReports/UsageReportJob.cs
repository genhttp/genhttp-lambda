using GenHTTP.Lambda.Configuration;
using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Background;
using GenHTTP.Lambda.Services.Problems;

namespace GenHTTP.Lambda.Services.UsageReports;

/// <summary>
/// Sends the usage report once a day, the first right after the server
/// came up.
/// </summary>
/// <remarks>
/// The scheduler starts its jobs once the server is answering, each on its
/// own, so a report that takes its full time limit to fail - a firewall that
/// drops the connection rather than refusing it - holds up nothing.
///
/// Switched off, a report that did not arrive while it was on is no problem
/// anymore: the operator decided it need not.
/// </remarks>
public sealed class UsageReportJob(IUsageReportService reports, IProblemService problems, LambdaOptions options) : IBackgroundJob
{

    public string Name => "Usage report";

    public TimeSpan Interval => options.UsageReportInterval;

    public async ValueTask ExecuteAsync(CancellationToken cancellation)
    {
        if (reports.Enabled)
        {
            await reports.SendAsync(cancellation);
        }
        else
        {
            await problems.SettleAsync(ProblemKind.UsageReport, ProblemSubjects.UsageReport, ProblemResolution.Disabled, cancellation);
        }
    }

}
