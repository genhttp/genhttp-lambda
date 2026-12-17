using GenHTTP.Lambda.Data;
using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Problems.Model;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Services.Problems;

/// <summary>
/// Reads the problems for the operator and hands every change to the
/// records (<see cref="ProblemRecords"/>), writing what this server noticed
/// before anything is read.
/// </summary>
public sealed class ProblemService(IDbContextFactory<LambdaDbContext> databases, ProblemQueue queue, ProblemRecords records,
                                   ILogger<ProblemService> logger) : IProblemService, IAsyncDisposable
{

    /// <summary>
    /// How many problems a page holds.
    /// </summary>
    public const int PageSize = 20;

    /// <summary>
    /// How many of the lambdas with open problems the dashboard names.
    /// </summary>
    public const int Named = 3;

    /// <summary>
    /// How many active problems of a lambda its page shows.
    /// </summary>
    public const int OfOneLambda = 5;

    /// <summary>
    /// How long a resolved problem is kept.
    /// </summary>
    public static readonly TimeSpan Kept = TimeSpan.FromDays(30);

    private const int Active = (int)ProblemState.Resolved;

    /// <summary>
    /// One flush at a time, so what was said of a problem is written in the
    /// order it was said.
    /// </summary>
    private readonly SemaphoreSlim _flushing = new(1, 1);

    #region The operator's

    public async ValueTask<ProblemPage> ListAsync(ProblemQuery query, int page, CancellationToken cancellation = default)
    {
        await FlushAsync(cancellation);

        await using var database = await databases.CreateDbContextAsync(cancellation);

        var problems = database.Problems.AsNoTracking();

        if (query.Kind is { } kind)
        {
            problems = problems.Where(p => p.Kind == kind);
        }

        if (query.Lambda is { Length: > 0 } lambda)
        {
            problems = problems.Where(p => p.LambdaKey == lambda);
        }

        var counted = await problems.GroupBy(p => p.State)
                                    .Select(g => new { State = g.Key, Count = g.Count() })
                                    .ToListAsync(cancellation);

        var counts = new ProblemCounts(counted.Where(c => c.State == ProblemState.Open).Sum(c => c.Count),
                                       counted.Where(c => c.State == ProblemState.Dismissed).Sum(c => c.Count),
                                       counted.Where(c => c.State == ProblemState.Resolved).Sum(c => c.Count));

        if (query.State is { } state)
        {
            problems = problems.Where(p => p.State == state);
        }

        var matched = query.State switch
        {
            ProblemState.Open => counts.Open,
            ProblemState.Dismissed => counts.Dismissed,
            ProblemState.Resolved => counts.Resolved,
            _ => counts.Open + counts.Dismissed + counts.Resolved
        };

        var rows = await problems.OrderByDescending(p => p.LastSeen)
                                 .ThenByDescending(p => p.Id)
                                 .Skip(Math.Max(0, page) * PageSize)
                                 .Take(PageSize)
                                 .ToListAsync(cancellation);

        return new ProblemPage(rows.Select(ProblemFormat.Read).ToList(), matched, counts);
    }

    public async ValueTask<Problem?> ReadAsync(long id, CancellationToken cancellation = default)
    {
        await FlushAsync(cancellation);

        await using var database = await databases.CreateDbContextAsync(cancellation);

        var row = await database.Problems.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, cancellation);

        return row != null ? ProblemFormat.Read(row) : null;
    }

    public async ValueTask<Problem> DismissAsync(long id, string? note, CancellationToken cancellation = default)
    {
        await FlushAsync(cancellation);

        return await records.DismissAsync(id, note, cancellation);
    }

    public async ValueTask<Problem> ResolveAsync(long id, string? note, CancellationToken cancellation = default)
    {
        await FlushAsync(cancellation);

        return await records.ResolveAsync(id, note, cancellation);
    }

    public async ValueTask<ProblemAttention> AttentionAsync(CancellationToken cancellation = default)
    {
        await FlushAsync(cancellation);

        await using var database = await databases.CreateDbContextAsync(cancellation);

        var open = database.Problems.AsNoTracking().Where(p => p.State == ProblemState.Open);

        var count = await open.CountAsync(cancellation);

        if (count == 0)
        {
            return ProblemAttention.None;
        }

        // the newest of each - few enough to read, bounded all the same
        var newest = await open.OrderByDescending(p => p.LastSeen)
                               .Take(200)
                               .Select(p => new { p.Kind, p.LambdaId, p.LambdaKey })
                               .ToListAsync(cancellation);

        // named where they can be opened: one that was deleted is a label only
        var lambdas = newest.Where(p => p.LambdaId != null && p.LambdaKey != null).Select(p => p.LambdaKey!).Distinct().Take(Named).ToList();

        var kinds = newest.Select(p => p.Kind).Distinct().ToList();

        return new ProblemAttention(count, lambdas, kinds);
    }

    public async ValueTask<IReadOnlyList<Problem>> OfLambdaAsync(long lambdaId, CancellationToken cancellation = default)
    {
        await FlushAsync(cancellation);

        await using var database = await databases.CreateDbContextAsync(cancellation);

        var rows = await database.Problems.AsNoTracking()
                                 .Where(p => p.LambdaId == lambdaId && (int)p.State < Active)
                                 .OrderBy(p => p.State)
                                 .ThenByDescending(p => p.LastSeen)
                                 .Take(OfOneLambda)
                                 .ToListAsync(cancellation);

        return rows.Select(ProblemFormat.Read).ToList();
    }

    #endregion

    #region The platform's

    public async ValueTask SettleLambdaAsync(long lambdaId, ProblemResolution resolution, int? online = null, CancellationToken cancellation = default)
    {
        try
        {
            // what was noticed of the version before is written first, so that it is settled too
            await FlushAsync(cancellation);

            await records.SettleLambdaAsync(lambdaId, resolution, online, cancellation);
        }
        catch (Exception e) when (!cancellation.IsCancellationRequested)
        {
            logger.LogWarning(e, "Failed to settle the problems of lambda #{LambdaId}", lambdaId);
        }
    }

    public async ValueTask DetachAsync(long lambdaId, CancellationToken cancellation = default)
    {
        try
        {
            await FlushAsync(cancellation);

            await records.DetachAsync(lambdaId, cancellation);
        }
        catch (Exception e) when (!cancellation.IsCancellationRequested)
        {
            logger.LogWarning(e, "Failed to settle the problems of deleted lambda #{LambdaId}", lambdaId);
        }
    }

    public async ValueTask SettleAsync(ProblemKind kind, string subject, ProblemResolution resolution, CancellationToken cancellation = default)
    {
        await FlushAsync(cancellation);

        await records.SettleAsync(kind, subject, resolution, cancellation);
    }

    public async ValueTask FlushAsync(CancellationToken cancellation = default)
    {
        await _flushing.WaitAsync(cancellation);

        try
        {
            var (sightings, dropped) = queue.Take();

            if (dropped > 0)
            {
                logger.LogWarning("Dropped {Count} problem(s) noticed beyond the {Most} waiting to be written", dropped, ProblemQueue.Most);
            }

            if (sightings.Count == 0)
            {
                return;
            }

            var failed = await records.WriteAsync(sightings, cancellation);

            foreach (var sighting in failed)
            {
                queue.Return(sighting);
            }

            // a build noticed as its lambda changed may have been written after
            // the change settled the lambda's problems
            if (sightings.Any(s => s is { Kind: ProblemKind.LambdaBuild, Notice: not null }))
            {
                await records.ReconcileAsync(cancellation);
            }
        }
        finally
        {
            _flushing.Release();
        }
    }

    public async ValueTask<int> PurgeAsync(DateTime? now = null, CancellationToken cancellation = default)
    {
        await FlushAsync(cancellation);

        await records.ReconcileAsync(cancellation);

        var purged = await records.PurgeAsync((now ?? DateTime.UtcNow) - Kept, cancellation);

        if (purged > 0)
        {
            logger.LogInformation("Removed {Count} problem(s) resolved more than {Days} days ago", purged, (int)Kept.TotalDays);
        }

        return purged;
    }

    #endregion

    #region Lifecycle

    public ValueTask DisposeAsync()
    {
        _flushing.Dispose();
        return ValueTask.CompletedTask;
    }

    #endregion

}
