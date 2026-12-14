using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Data;
using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Data;
using GenHTTP.Lambda.Services.Meta.Model;
using GenHTTP.Lambda.Services.Settings;

using Microsoft.EntityFrameworkCore;

namespace GenHTTP.Lambda.Services.Meta;

/// <summary>
/// The lambdas of the installation as the operator's panel lists them: a page
/// at a time, narrowed and ordered as asked, each with the features it uses.
/// </summary>
/// <remarks>
/// Every filter is a condition of the one query, so a page is counted and cut
/// by the database rather than in memory. What a lambda uses is read for the
/// lambdas of the page only - a handful of small lookups by their ids - since
/// the panel shows it on every row and would otherwise send the operator to
/// the editor of each.
/// </remarks>
public sealed class LambdaListing(IDbContextFactory<LambdaDbContext> databases, LambdaDescriber describer, ILimitsService limits, ICapabilityRules capabilities,
                                  ICapabilityCatalog catalog)
{

    #region Functionality

    /// <param name="ranks">
    /// An order the caller holds, by public key, the highest first - what is
    /// counted in memory, which the database cannot order by.
    /// </param>
    public async ValueTask<LambdaPage> ListAsync(LambdaQuery query, int skip, int take, IReadOnlyDictionary<string, long>? ranks = null,
                                                 CancellationToken cancellation = default)
    {
        await using var database = await databases.CreateDbContextAsync(cancellation);

        var all = database.Lambdas.AsNoTracking();

        // the demos are every installation's, so they are counted apart - and
        // listed only where they are asked for
        var demos = limits.TiersWhere(p => p.ReadOnly);

        if (!query.Demos && !(query.Tier is { } tier && demos.Contains(tier)))
        {
            all = all.Where(l => !demos.Contains(l.Tier));
        }

        var total = await all.CountAsync(cancellation);

        var deployed = await all.CountAsync(l => l.ActiveVersion != null, cancellation);

        var narrowed = Narrow(database, all, query, DateTime.UtcNow);

        var matched = await narrowed.CountAsync(cancellation);

        var lambdas = ranks != null
            ? await RankedAsync(narrowed, ranks, skip, take, cancellation)
            : await Order(narrowed, query.Order).Skip(skip)
                                                .Take(take)
                                                .ToListAsync(cancellation);

        var ids = lambdas.Select(l => l.Id).ToList();

        var versions = await database.Deployments.AsNoTracking()
                                     .Where(d => ids.Contains(d.LambdaId))
                                     .GroupBy(d => d.LambdaId)
                                     .Select(g => new { LambdaId = g.Key, Count = g.Count(), Latest = g.Max(d => d.Version) })
                                     .ToDictionaryAsync(g => g.LambdaId, cancellation);

        var uses = await UsesOfAsync(database, lambdas, cancellation);

        var decided = (await database.CapabilityGrants.AsNoTracking()
                                     .Where(g => ids.Contains(g.LambdaId))
                                     .ToListAsync(cancellation))
                      .ToLookup(g => g.LambdaId);

        return new LambdaPage([.. lambdas.Select(l => describer.Overview(l, versions.GetValueOrDefault(l.Id)?.Latest, versions.GetValueOrDefault(l.Id)?.Count ?? 0,
                                                                         [.. decided[l.Id]]) with
                              {
                                  Uses = uses[l.Id],
                                  Visited = l.LastSeen
                              })],
                              matched, total, deployed);
    }

    /// <summary>
    /// What each of these lambdas uses, by its id.
    /// </summary>
    public async ValueTask<IReadOnlyDictionary<long, LambdaUses>> UsesOfAsync(LambdaDbContext database, IReadOnlyCollection<LambdaEntity> lambdas,
                                                                              CancellationToken cancellation = default)
    {
        var ids = lambdas.Select(l => l.Id).ToList();

        var switched = (await database.CapabilityActivations.AsNoTracking()
                                      .Where(s => ids.Contains(s.LambdaId))
                                      .Select(s => new { s.LambdaId, Kind = s.Capability, Enabled = s.Active })
                                      .ToListAsync(cancellation))
                       .ToDictionary(s => (s.LambdaId, s.Kind), s => s.Enabled);

        var showcased = await database.Showcases.AsNoTracking()
                                      .Where(s => ids.Contains(s.LambdaId))
                                      .Select(s => s.LambdaId)
                                      .ToHashSetAsync(cancellation);

        var published = await database.Sources.AsNoTracking()
                                      .Where(s => s.Published && ids.Contains(s.LambdaId))
                                      .Select(s => s.LambdaId)
                                      .ToHashSetAsync(cancellation);

        var drafts = await database.Features.AsNoTracking()
                                   .Where(f => ids.Contains(f.LambdaId))
                                   .GroupBy(f => f.LambdaId)
                                   .Select(g => new { LambdaId = g.Key, Count = g.Count() })
                                   .ToDictionaryAsync(g => g.LambdaId, g => g.Count, cancellation);

        var decided = await database.CapabilityGrants.AsNoTracking()
                                    .Where(g => ids.Contains(g.LambdaId))
                                    .ToDictionaryAsync(g => (g.LambdaId, g.Capability), g => g.Status, cancellation);

        // as its owner switched it, or as the kind comes where they never did
        // - and it may use it
        bool Keeps(LambdaEntity lambda, DataKind kind)
            => capabilities.IsOn(kind.Id, lambda.Tier, decided.TryGetValue((lambda.Id, kind.Id), out var status) ? status : null,
                                 switched.TryGetValue((lambda.Id, kind.Id), out var on) ? on : null);

        return lambdas.ToDictionary(l => l.Id, l => new LambdaUses(
            Keeps(l, DataKinds.Database),
            Keeps(l, DataKinds.Workspace),
            Keeps(l, DataKinds.Secrets),
            l.AnalyticsSince,
            showcased.Contains(l.Id),
            published.Contains(l.Id),
            drafts.GetValueOrDefault(l.Id),
            l.View
        ));
    }

    #endregion

    #region Helpers

    private IQueryable<LambdaEntity> Narrow(LambdaDbContext database, IQueryable<LambdaEntity> query, LambdaQuery wanted, DateTime now)
    {
        if (!string.IsNullOrWhiteSpace(wanted.Search))
        {
            // keys and domains are kept in lower case, which a search is put
            // in too - some databases compare the letters as they are
            var term = wanted.Search.Trim().ToLowerInvariant();

            // the key and the domain are what an administrator has to go on
            // that is not the code itself, and what the panel shows
            query = query.Where(l => EF.Functions.Like(l.PublicKey, $"%{term}%")
                                  || (l.Domain != null && EF.Functions.Like(l.Domain, $"%{term}%")));
        }

        if (wanted.Tier is { } tier)
        {
            query = query.Where(l => l.Tier == tier);
        }

        if (wanted.View is { } view)
        {
            query = query.Where(l => l.View == view);
        }

        if (wanted.CreatedWithin is { } within)
        {
            var since = now - within;

            query = query.Where(l => l.Created >= since);
        }

        query = wanted.State switch
        {
            LambdaState.Online => query.Where(l => l.ActiveVersion != null),
            LambdaState.Offline => query.Where(l => l.ActiveVersion == null && l.Blocked == null),
            LambdaState.Blocked => query.Where(l => l.Blocked != null),
            LambdaState.Expiring => Expiring(query, now),
            _ => query
        };

        foreach (var feature in wanted.Uses ?? [])
        {
            query = Using(database, query, feature);
        }

        return query;
    }

    /// <summary>
    /// The lambdas that go offline or are removed soon unless they are used:
    /// quiet - not changed, visited or moved - since a moment that is the
    /// deadline less the time it allows (see <c>LambdaLifetime</c>).
    /// </summary>
    private IQueryable<LambdaEntity> Expiring(IQueryable<LambdaEntity> query, DateTime now)
    {
        var product = limits.Get();

        var expiring = limits.TiersWhere(p => p.ExpiresWhenUnused);

        var horizon = now + LambdaQuery.ExpiringWithin;

        var removed = horizon - product.RemovedAfter;

        var offline = horizon - product.OfflineAfter;

        return query.Where(l => expiring.Contains(l.Tier) && l.Blocked == null
                                && ((l.Modified < removed && (l.LastSeen == null || l.LastSeen < removed) && (l.TierChanged == null || l.TierChanged < removed))
                                    || (l.ActiveVersion != null && l.Modified < offline && (l.LastSeen == null || l.LastSeen < offline)
                                        && (l.TierChanged == null || l.TierChanged < offline))));
    }

    private IQueryable<LambdaEntity> Using(LambdaDbContext database, IQueryable<LambdaEntity> query, LambdaFeature feature)
    {
        // switched on, or never switched for a kind that comes switched on
        // where the lambda may use it: the operator allowed it, or its tier
        // does and nothing else was decided (see ICapabilityRules.IsOn)
        IQueryable<LambdaEntity> Keeping(DataKind kind)
        {
            var id = kind.Id;

            if (!kind.Default)
            {
                return query.Where(l => database.CapabilityActivations.Any(s => s.LambdaId == l.Id && s.Capability == id && s.Active));
            }

            var allowing = TierPolicies.All.Where(t => capabilities.RuleOf(id, t) == CapabilityRule.Allow).ToList();

            return query.Where(l => database.CapabilityActivations.Any(s => s.LambdaId == l.Id && s.Capability == id && s.Active)
                                    || (!database.CapabilityActivations.Any(s => s.LambdaId == l.Id && s.Capability == id)
                                        && (database.CapabilityGrants.Any(g => g.LambdaId == l.Id && g.Capability == id && g.Status == CapabilityGrantStatus.Allowed)
                                            || (allowing.Contains(l.Tier) && !database.CapabilityGrants.Any(g => g.LambdaId == l.Id && g.Capability == id)))));
        }

        switch (feature)
        {
            case LambdaFeature.Database:
                return Keeping(DataKinds.Database);
            case LambdaFeature.Workspace:
                return Keeping(DataKinds.Workspace);
            case LambdaFeature.Secrets:
                return Keeping(DataKinds.Secrets);
            case LambdaFeature.Analytics:
                return query.Where(l => l.AnalyticsSince != null);
            case LambdaFeature.Showcase:
                return query.Where(l => database.Showcases.Any(s => s.LambdaId == l.Id));
            case LambdaFeature.Source:
                return query.Where(l => database.Sources.Any(s => s.LambdaId == l.Id && s.Published));
            case LambdaFeature.Domain:
                return query.Where(l => l.Domain != null);
            case LambdaFeature.Drafts:
                return query.Where(l => database.Features.Any(f => f.LambdaId == l.Id));
            case LambdaFeature.Requested:
            {
                // a request for what the host no longer installs waits for nothing
                var installed = catalog.Installed.Select(c => c.Id).ToList();

                return query.Where(l => database.CapabilityGrants.Any(g => g.LambdaId == l.Id && g.Status == CapabilityGrantStatus.Requested && installed.Contains(g.Capability)));
            }
            case LambdaFeature.Connects:
            {
                // the operator's decision first, the tier's rule where there
                // is none - as ICapabilityRules.Grants reads it
                const string connectivity = CapabilityIds.Connectivity;

                var included = TierPolicies.All.Where(t => capabilities.RuleOf(connectivity, t) == CapabilityRule.Allow).ToList();

                return query.Where(l => database.CapabilityGrants.Any(g => g.LambdaId == l.Id && g.Capability == connectivity && g.Status == CapabilityGrantStatus.Allowed)
                                     || (!database.CapabilityGrants.Any(g => g.LambdaId == l.Id && g.Capability == connectivity) && included.Contains(l.Tier)));
            }
            default:
                return query;
        }
    }

    /// <summary>
    /// The page of the matched lambdas in the caller's order: the keys of all
    /// of them, the newest first, ranked in memory - a sort that keeps the
    /// order among equals - and then the page's lambdas read in full.
    /// </summary>
    private static async ValueTask<List<LambdaEntity>> RankedAsync(IQueryable<LambdaEntity> matched, IReadOnlyDictionary<string, long> ranks,
                                                                   int skip, int take, CancellationToken cancellation)
    {
        var keys = await Order(matched, LambdaOrder.Newest).Select(l => l.PublicKey)
                                                           .ToListAsync(cancellation);

        var page = keys.OrderByDescending(key => ranks.GetValueOrDefault(key))
                       .Skip(skip)
                       .Take(take)
                       .ToList();

        var read = await matched.Where(l => page.Contains(l.PublicKey))
                                .ToDictionaryAsync(l => l.PublicKey, cancellation);

        return [.. page.Where(read.ContainsKey).Select(key => read[key])];
    }

    private static IQueryable<LambdaEntity> Order(IQueryable<LambdaEntity> query, LambdaOrder order) => order switch
    {
        LambdaOrder.Oldest => query.OrderBy(l => l.Created),
        LambdaOrder.Changed => query.OrderByDescending(l => l.Modified),
        // never visited sorts last whichever way, as a lambda nobody opened is
        // the least recently visited of all
        LambdaOrder.Visited => query.OrderBy(l => l.LastSeen == null).ThenByDescending(l => l.LastSeen),
        LambdaOrder.Key => query.OrderBy(l => l.PublicKey),
        _ => query.OrderByDescending(l => l.Created)
    };

    #endregion

}
