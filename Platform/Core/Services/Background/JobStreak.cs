namespace GenHTTP.Lambda.Services.Background;

/// <summary>
/// How a job has been doing since the server started: whether a failure is a
/// problem yet, and whether a success says one is over.
/// </summary>
/// <remarks>
/// A job that fails once - a network that blinked, a database busy for a
/// moment - tries again on its next turn and is no problem. Several failures
/// in a row are: something is broken until somebody does something. A
/// success after them is over it, and so is the first success of a server
/// that started, which may find a problem from before its restart or of
/// another server whose job failed - each server runs the jobs.
/// </remarks>
public sealed class JobStreak
{

    /// <summary>
    /// How many failures in a row make a problem.
    /// </summary>
    public const int Problem = 3;

    private int _failed;

    private bool _succeeded;

    /// <summary>
    /// How many times in a row the job failed by now.
    /// </summary>
    public int InARow => _failed;

    /// <summary>
    /// Counts a failure, and says whether the job is a problem now.
    /// </summary>
    public bool Failed() => ++_failed >= Problem;

    /// <summary>
    /// Counts a success, and says whether it ends what may be a problem: the
    /// first since the server started, or since the job failed.
    /// </summary>
    public bool Succeeded()
    {
        var ends = !_succeeded || _failed > 0;

        _failed = 0;
        _succeeded = true;

        return ends;
    }

}
