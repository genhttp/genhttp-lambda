using System.Net;

using GenHTTP.Lambda.Configuration;
using GenHTTP.Lambda.Services.Blocking;
using GenHTTP.Lambda.Services.Census;
using GenHTTP.Lambda.Services.Meta;
using GenHTTP.Lambda.Services.Meta.Model;
using GenHTTP.Lambda.Services.Operator.Model;
using GenHTTP.Lambda.Services.Problems;
using GenHTTP.Lambda.Services.Telemetry;
using GenHTTP.Lambda.Services.UsageReports;

namespace GenHTTP.Lambda.Services.Operator;

/// <summary>
/// Assembles the operator's installation overview and enriches lambda pages
/// with in-memory request counters.
/// </summary>
public sealed class OperatorOverview(ICensusService census, IAddressBlocks blocks, IUsageReportService usageReports, IProblemService problems,
                                     ILambdaCatalog catalog, ITelemetryService telemetry, LambdaOptions options) : IOperatorOverview
{

    /// <summary>
    /// How many of the newest lambdas the overview names.
    /// </summary>
    private const int NewestShown = 6;

    /// <summary>
    /// How many of the lambdas that failed in the last hour the overview names.
    /// </summary>
    private const int FailingShown = 8;

    public async ValueTask<InstallationOverview> ReadAsync(IPAddress? caller, CancellationToken cancellation = default)
    {
        var counted = await census.CountAsync(cancellation);

        var held = blocks.List();

        var you = NetworkAddress.CallerRange(caller, options.UnblockableNetworks);

        var open = await problems.AttentionAsync(cancellation);

        var newest = await catalog.ListAsync(new LambdaQuery(), 0, NewestShown, cancellation);

        var activity = telemetry.DescribeLambdas();

        var failing = activity.Where(a => a.HourFailed > 0)
                              .OrderByDescending(a => a.HourFailed)
                              .Take(FailingShown)
                              .ToList();

        var disk = census.Disk() is ({ } size, { } free)
            ? (size, free)
            : ((long, long)?)null;

        return new InstallationOverview(
            counted,
            new OperatorAttention(
                counted.Uses.Requested,
                counted.RequestedSince,
                held.Count,
                you != null && held.Any(b => b.Address == you),
                usageReports.Enabled,
                open
            ),
            disk,
            Enrich(newest.Lambdas, activity),
            failing
        );
    }

    public async ValueTask<ListedLambdaPage> ListAsync(LambdaQuery query, int skip, int take, CancellationToken cancellation = default)
    {
        var activity = telemetry.DescribeLambdas();

        var page = query.Order switch
        {
            LambdaOrder.Requests => await catalog.ListRankedAsync(query, activity.ToDictionary(a => a.PublicKey, a => a.Requests, StringComparer.Ordinal), skip, take, cancellation),
            LambdaOrder.Errors => await catalog.ListRankedAsync(query, activity.ToDictionary(a => a.PublicKey, a => a.Failed, StringComparer.Ordinal), skip, take, cancellation),
            _ => await catalog.ListAsync(query, skip, take, cancellation)
        };

        return new ListedLambdaPage(Enrich(page.Lambdas, activity), page.Matched, page.Total, page.Deployed);
    }

    private static List<ListedLambda> Enrich(IReadOnlyList<LambdaOverview> lambdas, IReadOnlyList<LambdaActivity> activity)
    {
        // the counters are held per lambda in memory, so this is a lookup
        // rather than a join - and a lambda nobody has called is simply absent
        var byKey = activity.ToDictionary(a => a.PublicKey, StringComparer.Ordinal);

        return [.. lambdas.Select(l =>
        {
            var seen = byKey.GetValueOrDefault(l.PublicKey);

            return new ListedLambda(l, seen?.Requests ?? 0, seen?.Failed ?? 0, seen?.LastSeen);
        })];
    }

}
