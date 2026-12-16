using System.Globalization;

using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Data;
using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Capabilities.Model;
using GenHTTP.Lambda.Services.Settings;

using Microsoft.EntityFrameworkCore;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// Multi-host-safe daily quota accounting and per-lambda active concurrency
/// slot enforcement for the built-in <c>agent</c> capability.
/// </summary>
/// <remarks>
/// Backed solely by the platform database (<c>agent_task_usage</c> and
/// <c>agent_task_slots</c>) rather than host-local memory so multiple hosts
/// serving the same installation share both daily quotas and concurrency caps.
/// Feature previews pass their parent lambda's id and therefore share its grant,
/// daily allowance, and active slot.
/// </remarks>
public sealed class AgentTaskQuota(IDbContextFactory<LambdaDbContext> databases, ILimitsService limits)
{
    private readonly string _owner = Guid.NewGuid().ToString("N")[..12];

    /// <summary>Current UTC calendar day key (<c>yyyy-MM-dd</c>).</summary>
    public static string Today() => DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Next UTC midnight when today's quota resets.</summary>
    public static DateTime ResetsAt() => DateTime.UtcNow.Date.AddDays(1);

    /// <summary>
    /// Reads today's quota standing for one lambda (or a batch of lambdas' parent id).
    /// </summary>
    public async ValueTask<CapabilityQuota> StatusAsync(long lambdaId, LambdaTier tier, int? ownLimit, CancellationToken cancellation = default)
    {
        var day = Today();

        await using var database = await databases.CreateDbContextAsync(cancellation);

        var used = await database.AgentTaskUsage.AsNoTracking()
                                 .Where(u => u.LambdaId == lambdaId && u.Day == day)
                                 .Select(u => (int?)u.Used)
                                 .FirstOrDefaultAsync(cancellation) ?? 0;

        var effective = ownLimit ?? limits.PolicyOf(tier).AgentQueriesPerDay;

        return new CapabilityQuota(used, effective, ResetsAt(), ownLimit != null);
    }

    /// <summary>
    /// Acquires the single active task slot for <paramref name="lambdaId"/> across all hosts.
    /// Returns <c>false</c> when another task is already running for that lambda.
    /// </summary>
    public async ValueTask<bool> TryAcquireSlotAsync(long lambdaId, string taskId, TimeSpan lease, CancellationToken cancellation = default)
    {
        var now = DateTime.UtcNow;

        await using var database = await databases.CreateDbContextAsync(cancellation);

        // Reclaim any expired lease left behind by a crashed host before attempting insert.
        await database.AgentTaskSlots
                      .Where(s => s.LambdaId == lambdaId && s.Expires <= now)
                      .ExecuteDeleteAsync(cancellation);

        database.AgentTaskSlots.Add(new AgentTaskSlotEntity
        {
            LambdaId = lambdaId,
            TaskId = taskId,
            Owner = _owner,
            Started = now,
            Expires = now + lease
        });

        try
        {
            await database.SaveChangesAsync(cancellation);
            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
    }

    /// <summary>
    /// Releases the active task slot owned by <paramref name="taskId"/>.
    /// </summary>
    public async ValueTask ReleaseSlotAsync(long lambdaId, string taskId)
    {
        try
        {
            await using var database = await databases.CreateDbContextAsync(CancellationToken.None);

            await database.AgentTaskSlots
                          .Where(s => s.LambdaId == lambdaId && s.TaskId == taskId)
                          .ExecuteDeleteAsync(CancellationToken.None);
        }
        catch (Exception)
        {
            // Lease expires automatically if database release fails during shutdown.
        }
    }

    /// <summary>
    /// Atomically reserves one query against <paramref name="lambdaId"/>'s UTC-day allowance.
    /// Returns <c>false</c> when the daily allowance is zero or exhausted.
    /// </summary>
    public async ValueTask<(bool Reserved, string Day)> TryReserveAsync(long lambdaId, int? limit, CancellationToken cancellation = default)
    {
        var day = Today();

        if (limit == 0)
        {
            return (false, day);
        }

        await EnsureRowAsync(lambdaId, day, cancellation);

        await using var database = await databases.CreateDbContextAsync(cancellation);

        int updated;

        if (limit is { } cap)
        {
            updated = await database.AgentTaskUsage
                                    .Where(u => u.LambdaId == lambdaId && u.Day == day && u.Used < cap)
                                    .ExecuteUpdateAsync(s => s.SetProperty(u => u.Used, u => u.Used + 1), cancellation);
        }
        else
        {
            updated = await database.AgentTaskUsage
                                    .Where(u => u.LambdaId == lambdaId && u.Day == day)
                                    .ExecuteUpdateAsync(s => s.SetProperty(u => u.Used, u => u.Used + 1), cancellation);
        }

        return (updated > 0, day);
    }

    /// <summary>
    /// Refunds a previously reserved query (for Busy, Unavailable, or cancellation while queued).
    /// </summary>
    public async ValueTask RefundAsync(long lambdaId, string day)
    {
        try
        {
            await using var database = await databases.CreateDbContextAsync(CancellationToken.None);

            await database.AgentTaskUsage
                          .Where(u => u.LambdaId == lambdaId && u.Day == day && u.Used > 0)
                          .ExecuteUpdateAsync(s => s.SetProperty(u => u.Used, u => u.Used - 1), CancellationToken.None);
        }
        catch (Exception)
        {
            // Best effort during shutdown or transient failure.
        }
    }

    /// <summary>
    /// Records aggregate completion metrics for a spent task (no prompts or content).
    /// </summary>
    public async ValueTask RecordOutcomeAsync(long lambdaId, string day, bool completed, long durationMs)
    {
        try
        {
            var clampedMs = Math.Max(0L, durationMs);

            await using var database = await databases.CreateDbContextAsync(CancellationToken.None);

            if (completed)
            {
                await database.AgentTaskUsage
                              .Where(u => u.LambdaId == lambdaId && u.Day == day)
                              .ExecuteUpdateAsync(s => s.SetProperty(u => u.Completed, u => u.Completed + 1)
                                                        .SetProperty(u => u.DurationMs, u => u.DurationMs + clampedMs),
                                                  CancellationToken.None);
            }
            else
            {
                await database.AgentTaskUsage
                              .Where(u => u.LambdaId == lambdaId && u.Day == day)
                              .ExecuteUpdateAsync(s => s.SetProperty(u => u.Failed, u => u.Failed + 1)
                                                        .SetProperty(u => u.DurationMs, u => u.DurationMs + clampedMs),
                                                  CancellationToken.None);
            }
        }
        catch (Exception)
        {
            // Aggregate metrics must never fail a completed user call.
        }
    }

    private async ValueTask EnsureRowAsync(long lambdaId, string day, CancellationToken cancellation)
    {
        await using var database = await databases.CreateDbContextAsync(cancellation);

        var exists = await database.AgentTaskUsage.AsNoTracking()
                                   .AnyAsync(u => u.LambdaId == lambdaId && u.Day == day, cancellation);

        if (exists)
        {
            return;
        }

        database.AgentTaskUsage.Add(new AgentTaskUsageEntity
        {
            LambdaId = lambdaId,
            Day = day,
            Used = 0,
            Completed = 0,
            Failed = 0,
            DurationMs = 0
        });

        try
        {
            await database.SaveChangesAsync(cancellation);
        }
        catch (DbUpdateException)
        {
            // Another host inserted the same (lambda_id, day) row concurrently.
        }
    }

}
