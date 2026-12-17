namespace GenHTTP.Lambda.Data.Entities;

/// <summary>
/// Why a problem was resolved, stored as its number.
/// </summary>
/// <remarks>
/// Named by <see cref="ProblemResolutionNames"/>; a number no member has
/// reads as nothing recorded.
/// </remarks>
public enum ProblemResolution
{

    /// <summary>What failed works again, as a server of the same or a newer release saw it.</summary>
    Healed = 1,

    /// <summary>Another version of the lambda went online.</summary>
    Deployed = 2,

    /// <summary>The lambda was taken offline.</summary>
    Offline = 3,

    /// <summary>The lambda was blocked.</summary>
    Blocked = 4,

    /// <summary>The lambda was deleted.</summary>
    Deleted = 5,

    /// <summary>The operator resolved it.</summary>
    Operator = 6,

    /// <summary>What failed was switched off - the usage report.</summary>
    Disabled = 7

}
