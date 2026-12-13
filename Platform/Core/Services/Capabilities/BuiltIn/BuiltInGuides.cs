using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// What the capabilities of the platform write into their guides beside
/// their own words.
/// </summary>
/// <remarks>
/// The guide of a built-in capability is its section of <c>platform_guide</c>,
/// and what <c>read_capability</c> answers - one text, so the two cannot say
/// different things. What keeps it - the database, the files, the secrets -
/// may add a word about itself at the end, which the code it teaches does not
/// depend on.
/// </remarks>
internal static class BuiltInGuides
{

    /// <summary>
    /// What the given integration adds to the guide of what it keeps, as a
    /// paragraph of its own - or nothing.
    /// </summary>
    public static string Added(IIntegration integration, CapabilityGuideContext context)
        => integration.Guide(new GuideContext(context.Entry)) is { Length: > 0 } added ? $"\n{added.Trim()}" : "";

}
