using GenHTTP.Lambda.Configuration;
using GenHTTP.Lambda.Data;
using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Meta;
using GenHTTP.Lambda.Services.Problems.Model;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Services.Problems;

/// <summary>
/// Writes the problems, and is the one place a problem changes its state -
/// opened, merged into, dismissed, resolved - telling the observers once the
/// change is written.
/// </summary>
/// <remarks>
/// Several servers write the same rows, so every change reads the row, changes
/// it and writes it back on its revision: where another server wrote it
/// meanwhile the change is made again on what it wrote. Two servers opening
/// the same problem at once meet at the unique index over the active rows,
/// and the second merges into what the first opened. Each attempt has a
/// context of its own, since PostgreSQL takes back the whole transaction
/// that failed.
///
/// Nothing is written where nothing changes: a recovery, a deployment or a
/// block looks for an active problem first, since every write makes what the
/// servers hold of the lambdas stale (<see cref="DatabaseChanges"/>).
/// </remarks>
public sealed class ProblemRecords(IDbContextFactory<LambdaDbContext> databases, LambdaOptions options, IEnumerable<IProblemObserver> observers,
                                   ILogger<ProblemRecords> logger)
{
    private const int Attempts = 5;

    private const int Active = (int)ProblemState.Resolved;

    #region Sightings

    /// <summary>
    /// Writes what this server saw since it last wrote: the problems that
    /// went wrong merged into or opened, those found working resolved.
    /// </summary>
    /// <returns>What could not be written, to be tried again next time</returns>
    internal async ValueTask<List<ProblemQueue.Sighting>> WriteAsync(IReadOnlyList<ProblemQueue.Sighting> sightings, CancellationToken cancellation)
    {
        var failed = new List<ProblemQueue.Sighting>();

        var recoveries = sightings.Where(s => s.Notice == null).ToList();

        if (recoveries.Count > 0)
        {
            await HealAsync(recoveries, failed, cancellation);
        }

        foreach (var sighting in sightings.Where(s => s.Notice != null))
        {
            try
            {
                await NoticeAsync(sighting, sighting.Notice!, cancellation);
            }
            catch (Exception e) when (!cancellation.IsCancellationRequested)
            {
                logger.LogWarning(e, "Failed to write problem {Kind} '{Subject}'", ProblemKindNames.Name(sighting.Kind), sighting.Subject);

                failed.Add(sighting);
            }
        }

        return failed;
    }

    /// <summary>
    /// Resolves the active problems found working - one query for all of
    /// them, since most of what works never had a problem.
    /// </summary>
    private async ValueTask HealAsync(List<ProblemQueue.Sighting> recoveries, List<ProblemQueue.Sighting> failed, CancellationToken cancellation)
    {
        List<(long Id, ProblemKind Kind, string Subject)> active;

        await using (var database = await databases.CreateDbContextAsync(cancellation))
        {
            active = (await database.Problems.AsNoTracking()
                                    .Where(p => (int)p.State < Active)
                                    .Select(p => new { p.Id, p.Kind, p.Subject })
                                    .ToListAsync(cancellation))
                     .Select(p => (p.Id, p.Kind, p.Subject))
                     .ToList();
        }

        foreach (var recovery in recoveries)
        {
            foreach (var (id, _, _) in active.Where(a => a.Kind == recovery.Kind && a.Subject == recovery.Subject))
            {
                try
                {
                    await ChangeAsync(id, row =>
                    {
                        // an older server may still run what a newer one refuses
                        // while an installation is updated: only the release that
                        // saw it fail, or a newer one, takes it for healed
                        if (ReleaseOrder.Compare(options.Release, row.NewestRelease) < 0 || row.LastSeen > recovery.Last)
                        {
                            return false;
                        }

                        Resolve(row, ProblemResolution.Healed, null, recovery.Last);
                        return true;
                    }, cancellation);
                }
                catch (Exception e) when (!cancellation.IsCancellationRequested)
                {
                    logger.LogWarning(e, "Failed to write problem {Kind} '{Subject}'", ProblemKindNames.Name(recovery.Kind), recovery.Subject);

                    failed.Add(recovery);
                }
            }
        }
    }

    /// <summary>
    /// Merges what went wrong into the problem that is open or dismissed, or
    /// opens one.
    /// </summary>
    private async ValueTask NoticeAsync(ProblemQueue.Sighting sighting, ProblemNotice notice, CancellationToken cancellation)
    {
        for (var attempt = 1; ; attempt++)
        {
            await using var database = await databases.CreateDbContextAsync(cancellation);

            var row = await database.Problems.FirstOrDefaultAsync(p => p.Kind == notice.Kind && p.Subject == notice.Subject && (int)p.State < Active, cancellation);

            var opened = row == null;

            if (row == null)
            {
                if (!await StillTrueAsync(database, sighting, notice, cancellation))
                {
                    return;
                }

                row = new ProblemEntity
                {
                    Kind = notice.Kind,
                    Subject = notice.Subject,
                    State = ProblemState.Open,
                    LambdaId = notice.LambdaId,
                    LambdaKey = notice.LambdaKey,
                    Version = notice.Version,
                    Summary = notice.Summary,
                    FirstSeen = sighting.First,
                    LastSeen = sighting.Last,
                    NewestRelease = options.Release,
                    Releases = ProblemFormat.Released(null, options.Release),
                    Nodes = ProblemFormat.Seen(null, options.Node)
                };

                database.Problems.Add(row);
            }
            else
            {
                if (sighting.First < row.FirstSeen)
                {
                    row.FirstSeen = sighting.First;
                }

                if (sighting.Last > row.LastSeen)
                {
                    row.LastSeen = sighting.Last;
                }

                row.NewestRelease = ReleaseOrder.Newer(row.NewestRelease, options.Release);
                row.Releases = ProblemFormat.Released(row.Releases, options.Release);
                row.Nodes = ProblemFormat.Seen(row.Nodes, options.Node);

                row.LambdaId = notice.LambdaId ?? row.LambdaId;
                row.LambdaKey = notice.LambdaKey ?? row.LambdaKey;
                row.Summary = notice.Summary;
                row.Revision++;
            }

            row.Occurrences += sighting.Count;
            row.Details = ProblemFormat.Write(notice.Details);

            if (row.LambdaId is { } lambda && notice.LambdaKey == null)
            {
                row.LambdaKey = await database.Lambdas.Where(l => l.Id == lambda).Select(l => l.PublicKey).FirstOrDefaultAsync(cancellation) ?? row.LambdaKey;
            }

            try
            {
                await database.SaveChangesAsync(cancellation);
            }
            catch (DbUpdateException) when (attempt < Attempts)
            {
                // another server opened it or wrote it meanwhile: merge into what it wrote
                continue;
            }

            if (opened)
            {
                await TellAsync(new ProblemTransition(ProblemFormat.Read(row), null), cancellation);
            }

            return;
        }
    }

    /// <summary>
    /// Whether what was noticed is still worth opening a problem for.
    /// </summary>
    /// <remarks>
    /// A build is a problem only of the version a lambda has online, while it
    /// is not blocked: what went wrong before another version went online,
    /// before the lambda was taken offline, blocked or deleted, is over. Any
    /// other is over where a problem of it was resolved after it was seen -
    /// the operator closed it, or it was found working - and is noticed
    /// again where it goes on.
    /// </remarks>
    private static async ValueTask<bool> StillTrueAsync(LambdaDbContext database, ProblemQueue.Sighting sighting, ProblemNotice notice, CancellationToken cancellation)
    {
        if (notice.Kind == ProblemKind.LambdaBuild)
        {
            var lambda = await database.Lambdas.AsNoTracking()
                                       .Where(l => l.Id == notice.LambdaId)
                                       .Select(l => new { l.ActiveVersion, l.Blocked })
                                       .FirstOrDefaultAsync(cancellation);

            if (lambda == null || lambda.ActiveVersion != notice.Version || lambda.Blocked != null)
            {
                return false;
            }
        }

        var closed = await database.Problems.AsNoTracking()
                                   .Where(p => p.Kind == notice.Kind && p.Subject == notice.Subject && p.State == ProblemState.Resolved)
                                   .MaxAsync(p => p.Resolved, cancellation);

        return closed == null || closed < sighting.Last;
    }

    #endregion

    #region Lambdas

    /// <summary>
    /// Resolves the problems of a lambda that are over now that it changed:
    /// the builds of the versions it no longer has online - every one where it
    /// has none.
    /// </summary>
    /// <param name="online">The version it has online now, whose problem goes on where there is one</param>
    public async ValueTask SettleLambdaAsync(long lambdaId, ProblemResolution resolution, int? online, CancellationToken cancellation)
    {
        var ids = await ActiveAsync(lambdaId, ProblemKind.LambdaBuild, cancellation);

        foreach (var id in ids)
        {
            await ChangeAsync(id, row =>
            {
                if (online != null && row.Version == online)
                {
                    return false;
                }

                Resolve(row, resolution, null, DateTime.UtcNow);
                return true;
            }, cancellation);
        }
    }

    /// <summary>
    /// Resolves the problems of a lambda that was deleted and lets go of every
    /// problem it had: they keep its public key, so what is left of it - data
    /// that could not be removed - still says whose it was.
    /// </summary>
    public async ValueTask DetachAsync(long lambdaId, CancellationToken cancellation)
    {
        await SettleLambdaAsync(lambdaId, ProblemResolution.Deleted, null, cancellation);

        await using var database = await databases.CreateDbContextAsync(cancellation);

        if (await database.Problems.AnyAsync(p => p.LambdaId == lambdaId, cancellation))
        {
            // a revision of its own for every row, so no server's change to one is undone
            await database.Problems.Where(p => p.LambdaId == lambdaId)
                          .ExecuteUpdateAsync(p => p.SetProperty(x => x.LambdaId, (long?)null)
                                                    .SetProperty(x => x.Revision, x => x.Revision + 1), cancellation);
        }
    }

    /// <summary>
    /// Resolves the problem of a kind and subject, if one is open or
    /// dismissed - what failed was switched off.
    /// </summary>
    public async ValueTask SettleAsync(ProblemKind kind, string subject, ProblemResolution resolution, CancellationToken cancellation)
    {
        long? id;

        await using (var database = await databases.CreateDbContextAsync(cancellation))
        {
            id = await database.Problems.Where(p => p.Kind == kind && p.Subject == subject && (int)p.State < Active)
                               .Select(p => (long?)p.Id)
                               .FirstOrDefaultAsync(cancellation);
        }

        if (id is { } active)
        {
            await ChangeAsync(active, row =>
            {
                Resolve(row, resolution, null, DateTime.UtcNow);
                return true;
            }, cancellation);
        }
    }

    private async ValueTask<List<long>> ActiveAsync(long lambdaId, ProblemKind kind, CancellationToken cancellation)
    {
        await using var database = await databases.CreateDbContextAsync(cancellation);

        return await database.Problems.Where(p => p.LambdaId == lambdaId && p.Kind == kind && (int)p.State < Active)
                             .Select(p => p.Id)
                             .ToListAsync(cancellation);
    }

    /// <summary>
    /// Resolves the builds that are over without having been told: noticed
    /// as another version went online, the lambda was blocked or deleted.
    /// </summary>
    /// <remarks>
    /// What settles a lambda resolves its problems as it changes; a build
    /// noticed in the moment between is opened after, and found here.
    /// </remarks>
    public async ValueTask ReconcileAsync(CancellationToken cancellation)
    {
        List<(long Id, ProblemResolution Resolution)> over;

        await using (var database = await databases.CreateDbContextAsync(cancellation))
        {
            var builds = await database.Problems.AsNoTracking()
                                       .Where(p => p.Kind == ProblemKind.LambdaBuild && (int)p.State < Active)
                                       .Select(p => new { p.Id, p.LambdaId, p.Version })
                                       .ToListAsync(cancellation);

            if (builds.Count == 0)
            {
                return;
            }

            var ids = builds.Where(b => b.LambdaId != null).Select(b => b.LambdaId!.Value).Distinct().ToList();

            var lambdas = await database.Lambdas.AsNoTracking()
                                        .Where(l => ids.Contains(l.Id))
                                        .Select(l => new { l.Id, l.ActiveVersion, l.Blocked })
                                        .ToDictionaryAsync(l => l.Id, cancellation);

            over = builds.Select(b => (b.Id, Resolution: b.LambdaId is { } id && lambdas.TryGetValue(id, out var lambda)
                                                              ? lambda.Blocked != null ? ProblemResolution.Blocked
                                                              : lambda.ActiveVersion == null ? ProblemResolution.Offline
                                                              : lambda.ActiveVersion != b.Version ? ProblemResolution.Deployed
                                                              : (ProblemResolution?)null
                                                              : ProblemResolution.Deleted))
                         .Where(b => b.Resolution != null)
                         .Select(b => (b.Id, b.Resolution!.Value))
                         .ToList();
        }

        foreach (var (id, resolution) in over)
        {
            await ChangeAsync(id, row =>
            {
                Resolve(row, resolution, null, DateTime.UtcNow);
                return true;
            }, cancellation);
        }
    }

    #endregion

    #region The operator's

    /// <summary>
    /// Takes an open problem out of what waits for the operator, for as long
    /// as its cause lasts.
    /// </summary>
    /// <exception cref="LambdaException">There is no such problem, or it is resolved</exception>
    public async ValueTask<Problem> DismissAsync(long id, string? note, CancellationToken cancellation)
        => await DecideAsync(id, row =>
        {
            if (row.State == ProblemState.Open)
            {
                row.State = ProblemState.Dismissed;
                row.Dismissed = DateTime.UtcNow;
                row.DismissedNote = Note(note);
                return true;
            }

            return false;
        }, cancellation);

    /// <summary>
    /// Closes an open or dismissed problem: what happens again is a problem of
    /// its own.
    /// </summary>
    /// <exception cref="LambdaException">There is no such problem, or it is resolved</exception>
    public async ValueTask<Problem> ResolveAsync(long id, string? note, CancellationToken cancellation)
        => await DecideAsync(id, row =>
        {
            Resolve(row, ProblemResolution.Operator, Note(note), DateTime.UtcNow);
            return true;
        }, cancellation);

    private async ValueTask<Problem> DecideAsync(long id, Func<ProblemEntity, bool> decide, CancellationToken cancellation)
    {
        var problem = await ChangeAsync(id, row =>
        {
            if (row.State == ProblemState.Resolved)
            {
                throw LambdaException.Conflict($"Problem #{id} is resolved already: a resolved problem is kept as it was closed.");
            }

            return decide(row);
        }, cancellation);

        return problem ?? throw LambdaException.NotFound($"There is no problem #{id}.");
    }

    #endregion

    #region Retention

    /// <summary>
    /// Removes the problems resolved before a point in time.
    /// </summary>
    public async ValueTask<int> PurgeAsync(DateTime before, CancellationToken cancellation)
    {
        await using var database = await databases.CreateDbContextAsync(cancellation);

        var old = database.Problems.Where(p => p.State == ProblemState.Resolved && p.Resolved < before);

        if (!await old.AnyAsync(cancellation))
        {
            return 0;
        }

        return await old.ExecuteDeleteAsync(cancellation);
    }

    #endregion

    #region Helpers

    /// <summary>
    /// Changes a problem on the revision it was read at, reading it again
    /// where another server changed it meanwhile.
    /// </summary>
    /// <param name="change">Changes the row and says whether it did</param>
    /// <returns>The problem as it is now, or nothing where it is not there</returns>
    private async ValueTask<Problem?> ChangeAsync(long id, Func<ProblemEntity, bool> change, CancellationToken cancellation)
    {
        for (var attempt = 1; ; attempt++)
        {
            await using var database = await databases.CreateDbContextAsync(cancellation);

            var row = await database.Problems.FirstOrDefaultAsync(p => p.Id == id, cancellation);

            if (row == null)
            {
                return null;
            }

            var was = row.State;

            if (!change(row))
            {
                return ProblemFormat.Read(row);
            }

            row.Revision++;

            try
            {
                await database.SaveChangesAsync(cancellation);
            }
            catch (DbUpdateConcurrencyException) when (attempt < Attempts)
            {
                continue;
            }

            var problem = ProblemFormat.Read(row);

            if (row.State != was)
            {
                await TellAsync(new ProblemTransition(problem, was), cancellation);
            }

            return problem;
        }
    }

    private static void Resolve(ProblemEntity row, ProblemResolution resolution, string? note, DateTime at)
    {
        row.State = ProblemState.Resolved;
        row.Resolved = at;
        row.Resolution = resolution;
        row.ResolvedNote = note;
    }

    /// <summary>
    /// What the operator noted, as it is kept - nothing for a blank one.
    /// </summary>
    private static string? Note(string? note)
        => string.IsNullOrWhiteSpace(note) ? null : ProblemNotices.Cut(note.Trim(), Notes);

    /// <summary>
    /// How long a note of the operator may be, in characters.
    /// </summary>
    public const int Notes = 500;

    /// <summary>
    /// Tells every observer of a change of state, each on its own.
    /// </summary>
    private async ValueTask TellAsync(ProblemTransition transition, CancellationToken cancellation)
    {
        foreach (var observer in observers)
        {
            try
            {
                await observer.ChangedAsync(transition, cancellation);
            }
            catch (Exception e) when (!cancellation.IsCancellationRequested)
            {
                logger.LogWarning(e, "Failed to tell {Observer} of problem #{Problem}", observer.GetType().Name, transition.Problem.Id);
            }
        }
    }

    #endregion

}
