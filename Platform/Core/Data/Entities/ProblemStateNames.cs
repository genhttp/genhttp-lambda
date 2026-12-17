namespace GenHTTP.Lambda.Data.Entities;

/// <summary>
/// What the state of a problem is called wherever it leaves the platform.
/// </summary>
public static class ProblemStateNames
{

    public static string Name(ProblemState state) => state switch
    {
        ProblemState.Open => "open",
        ProblemState.Dismissed => "dismissed",
        _ => "resolved"
    };

    /// <summary>
    /// The state of a name, in any case.
    /// </summary>
    public static bool TryRead(string? name, out ProblemState state)
    {
        foreach (var known in Enum.GetValues<ProblemState>())
        {
            if (string.Equals(name?.Trim(), Name(known), StringComparison.OrdinalIgnoreCase))
            {
                state = known;
                return true;
            }
        }

        state = default;
        return false;
    }

}
