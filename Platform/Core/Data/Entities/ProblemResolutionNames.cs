namespace GenHTTP.Lambda.Data.Entities;

/// <summary>
/// What the reason a problem was resolved is called wherever it leaves the
/// platform.
/// </summary>
public static class ProblemResolutionNames
{

    public static string? Name(ProblemResolution? resolution) => resolution switch
    {
        ProblemResolution.Healed => "healed",
        ProblemResolution.Deployed => "deployed",
        ProblemResolution.Offline => "offline",
        ProblemResolution.Blocked => "blocked",
        ProblemResolution.Deleted => "deleted",
        ProblemResolution.Operator => "operator",
        ProblemResolution.Disabled => "disabled",
        _ => null
    };

}
