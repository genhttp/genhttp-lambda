using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Logging;
using GenHTTP.Lambda.Services.Deployment.Model;

namespace GenHTTP.Lambda.Services.Meta.Model;

/// <summary>
/// A lambda that has been looked up by its public key and is ready to run.
/// </summary>
/// <param name="Tier">Read on every request, so a lambda moved to another tier runs under its limits from the next one on</param>
/// <param name="Settings">
/// What it is built with: the capabilities it may use, and those its owner switched off - read on every request for the
/// same reason as the tier, since they are compiled in: a switch, or a decision of the operator, builds it again on the
/// next one. Said once, for whatever asks for its handler: a build is served as it was only to settings it covers, so
/// the warm-up at startup and a request putting these together apart would build it twice.
/// </param>
/// <param name="Feature">
/// The feature whose preview is being served, or nothing for the lambda itself. A preview runs the feature's files
/// against the feature's copy of the data, and is kept out of the lambda's figures.
/// </param>
/// <param name="AnalyticsSince">
/// Since when its owner has its visits counted, or nothing while analytics are off - read on every request, so
/// switching them on counts from the next one, and switching them off stops at once.
/// </param>
public sealed record ResolvedLambda(long Id, string PublicKey, LambdaTier Tier, int ActiveVersion, DateTime DeployedAt,
                                    BuildSettings Settings, ResolvedFeature? Feature = null, DateTime? AnalyticsSince = null)
{

    /// <summary>
    /// The lambda - or the preview of its feature - as the log names it.
    /// </summary>
    /// <remarks>
    /// Made once with what it names: every request names it in its line, and
    /// in everything the lambda prints while it answers.
    /// </remarks>
    public LogLambda Log { get; } = new(Id, PublicKey, Feature?.Id);

}
