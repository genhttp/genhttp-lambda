using System.Globalization;

namespace GenHTTP.Lambda.Services.Problems;

/// <summary>
/// What within its kind a problem is about, as the platform names it - the
/// one place these names are made, so what notices a problem and what heals
/// it name it alike.
/// </summary>
/// <remarks>
/// Stored, so a name made here never changes: one renamed would leave the
/// problems named the old way open for good. Lambdas and drafts by their
/// ids, which never change, rather than their keys, which may.
/// </remarks>
public static class ProblemSubjects
{

    /// <summary>A version of a lambda, as it is online.</summary>
    public static string Build(long lambdaId, int version) => string.Create(CultureInfo.InvariantCulture, $"{lambdaId}/{version}");

    /// <summary>A demo, by the id of its template.</summary>
    public static string Demo(string id) => id;

    /// <summary>A job of the platform, by its name.</summary>
    public static string Job(string name) => name;

    /// <summary>The usage report, of which there is one.</summary>
    public const string UsageReport = "usage-report";

    /// <summary>The secrets of the installation, which one key opens.</summary>
    public const string Secrets = "secrets";

    /// <summary>What a capability kept for a lambda, deleted.</summary>
    public static string LambdaData(string capability, long lambdaId) => string.Create(CultureInfo.InvariantCulture, $"{capability}/{lambdaId}");

    /// <summary>What a capability kept for a draft of a lambda, ended.</summary>
    public static string DraftData(string capability, long lambdaId, long featureId) => string.Create(CultureInfo.InvariantCulture, $"{capability}/{lambdaId}/{featureId}");

}
