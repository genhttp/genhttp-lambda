namespace GenHTTP.Lambda.Data.Entities;

/// <summary>
/// What a kind of problem is called wherever it leaves the platform.
/// </summary>
public static class ProblemKindNames
{

    public static string Name(ProblemKind kind) => kind switch
    {
        ProblemKind.LambdaBuild => "lambda-build",
        ProblemKind.DemoPreparation => "demo",
        ProblemKind.JobFailing => "job",
        ProblemKind.UsageReport => "usage-report",
        ProblemKind.SecretsUnreadable => "secrets",
        ProblemKind.OrphanedData => "orphaned-data",
        _ => "unknown"
    };

    /// <summary>
    /// The kind of a name, in any case.
    /// </summary>
    public static bool TryRead(string? name, out ProblemKind kind)
    {
        foreach (var known in Enum.GetValues<ProblemKind>())
        {
            if (string.Equals(name?.Trim(), Name(known), StringComparison.OrdinalIgnoreCase))
            {
                kind = known;
                return true;
            }
        }

        kind = default;
        return false;
    }

}
