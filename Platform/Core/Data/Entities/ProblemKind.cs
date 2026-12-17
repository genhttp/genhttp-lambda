namespace GenHTTP.Lambda.Data.Entities;

/// <summary>
/// What a problem the operator is shown is about, stored as its number.
/// </summary>
/// <remarks>
/// A state that lasts and that somebody can do something about, never one
/// request that failed. Named by <see cref="ProblemKindNames"/>; a member
/// keeps its number for good, a new one takes the next.
/// </remarks>
public enum ProblemKind
{

    /// <summary>The version a lambda has online does not build or start.</summary>
    LambdaBuild = 1,

    /// <summary>A demo could not be prepared as the server started.</summary>
    DemoPreparation = 2,

    /// <summary>A job of the platform failed several times in a row.</summary>
    JobFailing = 3,

    /// <summary>The daily usage report did not arrive.</summary>
    UsageReport = 4,

    /// <summary>A secret could not be opened with the key of the server.</summary>
    SecretsUnreadable = 5,

    /// <summary>The data of a deleted lambda or draft could not be removed.</summary>
    OrphanedData = 6

}
