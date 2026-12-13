using System.Net;

using GenHTTP.Lambda.Services.Meta.Model;
using GenHTTP.Lambda.Services.Operator.Model;

namespace GenHTTP.Lambda.Services.Operator;

/// <summary>
/// Assembles the installation overview and enriches lambda listings with live
/// activity for the operator's REST API and MCP endpoint.
/// </summary>
public interface IOperatorOverview
{

    /// <summary>
    /// Reads the installation at a glance: counts, what waits for a decision,
    /// disk space, the newest lambdas and those failing in the last hour.
    /// </summary>
    ValueTask<InstallationOverview> ReadAsync(IPAddress? caller, CancellationToken cancellation = default);

    /// <summary>
    /// One page of the lambdas, narrowed and ordered as asked, each with the
    /// requests it answered and failed since the server came up.
    /// </summary>
    /// <remarks>
    /// The one place both are at hand: what the platform keeps, which the
    /// catalog narrows and orders, and what it counts in memory - so ordering
    /// by the requests or the errors ranks every matched lambda by its counter
    /// before the page is cut.
    /// </remarks>
    ValueTask<ListedLambdaPage> ListAsync(LambdaQuery query, int skip, int take, CancellationToken cancellation = default);

}
