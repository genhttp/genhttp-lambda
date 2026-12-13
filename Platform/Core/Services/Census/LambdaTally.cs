using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Data;
using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Agents;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Data;
using GenHTTP.Lambda.Services.Meta.Model;
using GenHTTP.Lambda.Services.Settings;

using Microsoft.EntityFrameworkCore;

namespace GenHTTP.Lambda.Services.Census;

/// <summary>
/// Counts the lambdas of the installation: how many, in which state and tier,
/// how recent, and which of the platform's features they use.
/// </summary>
/// <remarks>
/// One read of the lambdas' rows and a few counts beside it, done in memory -
/// a row is a few dozen bytes, and the conditions the counts need (when a
/// sandbox lambda expires, whether one may connect) are read off the tier's
/// policy, which the database does not hold. Awaited, like every query of the
/// platform's records, one after another on the one context.
/// </remarks>
public sealed class LambdaTally(IDbContextFactory<LambdaDbContext> databases, ILimitsService limits, ICapabilityRules capabilities, IAgentService agents)
{

    /// <summary>
    /// How far back what is recent reaches.
    /// </summary>
    private static readonly TimeSpan Month = TimeSpan.FromDays(30);

    #region Functionality

    public async ValueTask<LambdaCensus> CountAsync(DateTime now, CancellationToken cancellation = default)
    {
        await using var database = await databases.CreateDbContextAsync(cancellation);

        var demos = limits.TiersWhere(p => p.ReadOnly);

        var rows = await database.Lambdas.AsNoTracking()
                                 .Select(l => new Row(l.Id, l.Tier, l.ActiveVersion, l.Blocked, l.Created, l.Modified, l.LastSeen, l.TierChanged, l.View,
                                                      l.Domain, l.AnalyticsSince))
                                 .ToListAsync(cancellation);

        var connectivity = await database.CapabilityGrants.AsNoTracking()
                                         .Where(g => g.Capability == CapabilityIds.Connectivity)
                                         .ToDictionaryAsync(g => g.LambdaId, cancellation);

        CapabilityGrantStatus? Connectivity(Row lambda) => connectivity.TryGetValue(lambda.Id, out var decided) ? decided.Status : null;

        var tiers = rows.GroupBy(l => l.Tier).ToDictionary(g => g.Key, g => g.Count());

        var lambdas = rows.Where(l => !demos.Contains(l.Tier)).ToList();

        var ids = lambdas.Select(l => l.Id).ToHashSet();

        var switched = (await database.CapabilityActivations.AsNoTracking()
                                      .Select(s => new { s.LambdaId, Kind = s.Capability, Enabled = s.Active })
                                      .ToListAsync(cancellation))
                       .Where(s => ids.Contains(s.LambdaId))
                       .ToList();

        // as their owners switched it, or as the kind comes where they never did
        int Keeping(DataKind kind) => kind.Default
            ? ids.Count - switched.Count(s => s.Kind == kind.Id && !s.Enabled)
            : switched.Count(s => s.Kind == kind.Id && s.Enabled);

        int Among(IEnumerable<long> owners) => owners.Distinct().Count(ids.Contains);

        var showcased = Among(await database.Showcases.AsNoTracking().Select(s => s.LambdaId).ToListAsync(cancellation));

        var published = Among(await database.Sources.AsNoTracking().Where(s => s.Published).Select(s => s.LambdaId).ToListAsync(cancellation));

        var drafting = Among(await database.Features.AsNoTracking().Select(f => f.LambdaId).ToListAsync(cancellation));

        var versions = await database.Deployments.CountAsync(d => !demos.Contains(d.Lambda!.Tier), cancellation);

        var recent = now - Month;

        var saved = (await database.Deployments.AsNoTracking()
                                   .Where(d => d.Created >= recent && !demos.Contains(d.Lambda!.Tier))
                                   .GroupBy(d => d.Origin)
                                   .Select(g => new { Origin = g.Key, Count = g.Count() })
                                   .ToListAsync(cancellation))
                    // by name, the unrecorded first, as the panel lists them
                    .GroupBy(g => VersionOriginNames.Name(g.Origin))
                    .OrderBy(g => g.Key != null)
                    .ThenBy(g => g.Key, StringComparer.Ordinal)
                    .ToDictionary(g => g.Key ?? "unknown", g => g.Sum(o => o.Count));

        // what the agent wrote of those, by each value of each option - those
        // written before the options were the integration's by their model
        // and effort, which are the options model and effort now
        var written = await database.Deployments.AsNoTracking()
                                    .Where(d => d.Created >= recent && d.Writer == VersionWriter.BuildAgent && !demos.Contains(d.Lambda!.Tier))
                                    .GroupBy(d => new { d.AgentOptions, d.AgentModel, d.AgentEffort })
                                    .Select(g => new { g.Key.AgentOptions, g.Key.AgentModel, g.Key.AgentEffort, Count = g.Count() })
                                    .ToListAsync(cancellation);

        var options = StoredOptions.Tally(written.Select(w => (StoredOptions.Of(w.AgentOptions, w.AgentModel, w.AgentEffort), w.Count)), KnownOptions());

        var models = options.GetValueOrDefault(AgentModelNames.ModelOption) ?? new Dictionary<string, int>();
        var efforts = options.GetValueOrDefault(AgentModelNames.EffortOption) ?? new Dictionary<string, int>();

        var product = limits.Get();

        var horizon = now + LambdaQuery.ExpiringWithin;

        bool Expires(Row lambda) => limits.PolicyOf(lambda.Tier).ExpiresWhenUnused && lambda.Blocked == null;

        bool GoingOffline(Row lambda) => Expires(lambda) && lambda.ActiveVersion != null && lambda.Quiet + product.OfflineAfter <= horizon;

        bool Removed(Row lambda) => Expires(lambda) && lambda.Quiet + product.RemovedAfter <= horizon;

        return new LambdaCensus(
            now,
            lambdas.Count,
            rows.Count - lambdas.Count,
            lambdas.Count(l => l.ActiveVersion != null),
            lambdas.Count(l => l.ActiveVersion == null && l.Blocked == null),
            lambdas.Count(l => l.Blocked != null),
            tiers,
            lambdas.Count(l => l.Created >= now.AddDays(-1)),
            lambdas.Count(l => l.Created >= now.AddDays(-7)),
            lambdas.Count(l => l.Created >= recent),
            lambdas.Count(l => l.Modified >= recent || l.LastSeen >= recent),
            lambdas.Count(l => GoingOffline(l)),
            lambdas.Count(l => Removed(l)),
            lambdas.Count(l => GoingOffline(l) || Removed(l)),
            new CensusUses(
                Keeping(DataKinds.Database),
                Keeping(DataKinds.Workspace),
                Keeping(DataKinds.Secrets),
                lambdas.Count(l => l.AnalyticsSince != null),
                showcased,
                published,
                lambdas.Count(l => l.Domain != null),
                drafting,
                // the operator's decision first, the tier's rule where there is none
                lambdas.Count(l => capabilities.Grants(CapabilityIds.Connectivity, l.Tier, Connectivity(l))),
                lambdas.Count(l => Connectivity(l) == CapabilityGrantStatus.Requested)
            ),
            lambdas.Count(l => l.View == EditorView.Simple),
            lambdas.Count(l => l.View == EditorView.Full),
            versions,
            saved,
            models,
            efforts,
            lambdas.Where(l => Connectivity(l) == CapabilityGrantStatus.Requested).Min(l => (DateTime?)connectivity[l.Id].Changed),
            options
        );
    }

    #endregion

    #region Helpers

    /// <summary>
    /// The values of the agent's options, counted at zero where nothing ran on
    /// them - so the panel lists every value it offers.
    /// </summary>
    private IReadOnlyDictionary<string, IReadOnlyList<string>> KnownOptions()
        => agents.Capabilities?.Options.ToDictionary(o => o.Name, o => (IReadOnlyList<string>)[.. o.Values.Select(v => v.Name)], StringComparer.Ordinal)
           ?? new Dictionary<string, IReadOnlyList<string>>();

    private sealed record Row(long Id, LambdaTier Tier, int? ActiveVersion, DateTime? Blocked, DateTime Created, DateTime Modified,
                              DateTime? LastSeen, DateTime? TierChanged, EditorView View, string? Domain, DateTime? AnalyticsSince)
    {

        /// <summary>
        /// Since when it was not used: changed, visited or moved into its tier,
        /// as <c>LambdaLifetime</c> reads it.
        /// </summary>
        public DateTime Quiet
        {
            get
            {
                var used = LastSeen > Modified ? LastSeen.Value : Modified;

                return TierChanged > used ? TierChanged.Value : used;
            }
        }

    }

    #endregion

}
