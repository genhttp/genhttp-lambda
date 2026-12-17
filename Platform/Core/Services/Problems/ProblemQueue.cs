using System.Collections.Concurrent;

using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Problems.Model;

namespace GenHTTP.Lambda.Services.Problems;

/// <summary>
/// What this server noticed of the problems and has not written down yet,
/// one entry per problem.
/// </summary>
/// <remarks>
/// A build failing again and again is one entry counted up, not a line per
/// time; whichever was said last of a problem wins, so one noticed and found
/// working again before it was written is never opened, and one found
/// working and failing again is not taken for healed. Without a lock: an
/// entry is swapped for the next as a whole.
///
/// Bounded, since what fills it may come from outside: beyond so many
/// problems waiting, what is new is dropped and counted - it is noticed again
/// the next time it happens. Lost on a restart, as what the analytics queue
/// holds is: what goes on going wrong is noticed again.
/// </remarks>
public sealed class ProblemQueue : IProblemReporter
{

    /// <summary>
    /// How many problems may wait to be written at most.
    /// </summary>
    public const int Most = 1000;

    private readonly ConcurrentDictionary<(ProblemKind Kind, string Subject), Sighting> _waiting = new();

    private int _count;

    private long _dropped;

    #region Functionality

    public void Notice(ProblemNotice notice)
    {
        var now = DateTime.UtcNow;

        Put((notice.Kind, notice.Subject),
            () => new Sighting(notice.Kind, notice.Subject, notice, now, now, 1),
            was => was.Notice != null
                ? was with { Notice = notice, Last = now, Count = was.Count + 1 }
                : new Sighting(notice.Kind, notice.Subject, notice, now, now, 1));
    }

    public void Recover(ProblemKind kind, string subject)
    {
        var now = DateTime.UtcNow;

        // what was noticed before it worked again was a moment, not a problem
        Put((kind, subject),
            () => new Sighting(kind, subject, null, now, now, 0),
            _ => new Sighting(kind, subject, null, now, now, 0));
    }

    /// <summary>
    /// Takes whatever waits, and how many were dropped since it was last asked.
    /// </summary>
    /// <remarks>
    /// An entry changed while this walks is taken as it was or left for the
    /// next time, never both: it is removed only as it was read.
    /// </remarks>
    internal (List<Sighting> Sightings, long Dropped) Take()
    {
        var taken = new List<Sighting>();

        foreach (var (key, sighting) in _waiting)
        {
            if (_waiting.TryRemove(new KeyValuePair<(ProblemKind, string), Sighting>(key, sighting)))
            {
                Interlocked.Decrement(ref _count);

                taken.Add(sighting);
            }
        }

        return (taken, Interlocked.Exchange(ref _dropped, 0));
    }

    /// <summary>
    /// Puts something said back where it could not be written, unless
    /// something newer was said of it meanwhile.
    /// </summary>
    internal void Return(Sighting sighting)
        => Put((sighting.Kind, sighting.Subject), () => sighting,
               newer => newer.Notice != null && sighting.Notice != null
                   ? newer with { First = sighting.First < newer.First ? sighting.First : newer.First, Count = newer.Count + sighting.Count }
                   : newer);

    private void Put((ProblemKind, string) key, Func<Sighting> fresh, Func<Sighting, Sighting> next)
    {
        while (true)
        {
            if (_waiting.TryGetValue(key, out var was))
            {
                if (_waiting.TryUpdate(key, next(was), was))
                {
                    return;
                }

                continue;
            }

            if (Interlocked.Increment(ref _count) > Most)
            {
                Interlocked.Decrement(ref _count);
                Interlocked.Increment(ref _dropped);

                return;
            }

            if (_waiting.TryAdd(key, fresh()))
            {
                return;
            }

            Interlocked.Decrement(ref _count);
        }
    }

    #endregion

    /// <summary>
    /// What this server saw of one problem since it last wrote it down: that
    /// it went wrong, how often and when - or, without a notice, that it
    /// works again as of <see cref="Last"/>.
    /// </summary>
    /// <param name="Notice">What was noticed last, or nothing where it was found working last</param>
    /// <param name="First">When it was first seen since</param>
    /// <param name="Last">When it was last seen, or found working</param>
    /// <param name="Count">How often it was seen</param>
    internal sealed record Sighting(ProblemKind Kind, string Subject, ProblemNotice? Notice, DateTime First, DateTime Last, long Count);

}
