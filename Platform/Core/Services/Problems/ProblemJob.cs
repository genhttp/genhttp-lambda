using GenHTTP.Lambda.Services.Background;

namespace GenHTTP.Lambda.Services.Problems;

/// <summary>
/// Writes what this server noticed of the problems every half a minute, and
/// once a day removes what was resolved long ago.
/// </summary>
/// <remarks>
/// Half a minute keeps what was noticed close to what the operator sees, who
/// sees it at once anyway (every read writes what waits first), while a lambda
/// failing on every request is written once in that time: every write makes
/// what the servers hold of the lambdas stale.
/// </remarks>
public sealed class ProblemJob(IProblemService problems) : IBackgroundJob
{

    /// <summary>
    /// How often old problems are removed.
    /// </summary>
    private static readonly TimeSpan Daily = TimeSpan.FromDays(1);

    private DateTime _purged = DateTime.MinValue;

    public string Name => "problems";

    public TimeSpan Interval => TimeSpan.FromSeconds(30);

    public async ValueTask ExecuteAsync(CancellationToken cancellation)
    {
        await problems.FlushAsync(cancellation);

        var now = DateTime.UtcNow;

        if (now - _purged >= Daily)
        {
            await problems.PurgeAsync(now, cancellation);

            _purged = now;
        }
    }

}
