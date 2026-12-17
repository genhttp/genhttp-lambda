namespace GenHTTP.Lambda.Data.Entities;

/// <summary>
/// Where a problem stands, stored as its number.
/// </summary>
/// <remarks>
/// Open and dismissed are active - at most one of each kind and subject
/// across every server of the installation - and resolved is history, never
/// changed again. Named by <see cref="ProblemStateNames"/>; a number no
/// member has reads as resolved, the least it could ask of the operator.
/// </remarks>
public enum ProblemState
{

    /// <summary>Waits for the operator: counted, marked and on the dashboard.</summary>
    Open = 0,

    /// <summary>Silenced by the operator, and still followed until its cause is gone.</summary>
    Dismissed = 1,

    /// <summary>Over: its cause went, or the operator closed it.</summary>
    Resolved = 2

}
