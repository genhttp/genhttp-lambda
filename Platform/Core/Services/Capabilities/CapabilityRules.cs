using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Configuration;
using GenHTTP.Lambda.Data;
using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Capabilities.Model;
using GenHTTP.Lambda.Services.Data;
using GenHTTP.Lambda.Services.Deployment.Model;
using GenHTTP.Lambda.Services.Meta;
using GenHTTP.Lambda.Services.Settings;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// Keeps what each tier allows of the capabilities, and answers what a lambda
/// may use of them.
/// </summary>
/// <remarks>
/// A rule nobody saved is what the capability comes with
/// (<see cref="CapabilityInfo.Defaults"/>), and a tier it says nothing about
/// is denied: a capability somebody installs is offered where they said, and
/// nowhere else. What the operator saved is kept per capability and tier
/// (<c>capabilities.{id}.{tier}</c>), every tier as it was in the form, so a
/// later release changing what a capability comes with changes nothing the
/// operator decided.
/// </remarks>
public sealed class CapabilityRules(IDbContextFactory<LambdaDbContext> databases, ICapabilityCatalog catalog, ILimitsService limits,
                                    LambdaOptions options, ILogger<CapabilityRules> logger)
    : ICapabilityRules
{
    private const string Prefix = "capabilities.";

    // what the operator saves is written one at a time, so a save does not
    // start from what another is replacing
    private readonly SemaphoreSlim _turn = new(1, 1);

    private volatile IReadOnlyDictionary<string, TierRules>? _current;

    #region Reading

    public IReadOnlyList<TierRules> Rules
    {
        get
        {
            var current = Current();
            return [.. catalog.Installed.Select(c => current[c.Id])];
        }
    }

    public CapabilityRule RuleOf(string capability, LambdaTier tier)
        => Current().TryGetValue(capability, out var rules) && rules.Rules.TryGetValue(tier, out var rule) ? rule : CapabilityRule.Deny;

    public bool IsOffered(string capability) => Enum.GetValues<LambdaTier>().Any(t => RuleOf(capability, t) != CapabilityRule.Deny);

    /// <remarks>
    /// What the operator decided about the lambda comes first, either way. A
    /// request that waits grants nothing until it is allowed - in a tier that
    /// allows the capability, an owner only asks after a decline, which asking
    /// again does not undo.
    /// </remarks>
    public bool Grants(string capability, LambdaTier tier, CapabilityGrantStatus? status)
    {
        if (catalog.Find(capability) == null)
        {
            return false;
        }

        return status switch
        {
            CapabilityGrantStatus.Allowed => true,
            CapabilityGrantStatus.Requested or CapabilityGrantStatus.Declined => false,
            _ => RuleOf(capability, tier) == CapabilityRule.Allow
        };
    }

    public CapabilityGrantInfo Describe(string capability, LambdaTier tier, CapabilityGrantEntity? decided)
        => new(capability, Grants(capability, tier, decided?.Status), RuleOf(capability, tier), decided?.Status, decided?.Changed, decided?.Purpose, decided?.Note);

    public IReadOnlyList<LambdaTier> OfferedIn(string capability, LambdaTier but)
        => [.. limits.TiersWhere(p => !p.ReadOnly).Where(t => t != but && RuleOf(capability, t) != CapabilityRule.Deny)];

    public string Refusal(string capability, LambdaTier tier, CapabilityGrantEntity? decided)
        => CapabilityRefusals.NotGranted(catalog.Require(capability), tier, RuleOf(capability, tier), decided, OfferedIn(capability, tier));

    #endregion

    #region Switched on

    /// <remarks>
    /// As it comes only while the lambda may use it: a lambda that may not
    /// was never handed it, so it holds nothing of it - but for what it held
    /// while it could, which was written down as switched on as the grant
    /// went (see <see cref="KeepDefaultsAsync"/>).
    /// </remarks>
    public bool IsOn(string capability, LambdaTier tier, CapabilityGrantStatus? status, bool? switched)
        => switched ?? (catalog.Find(capability) is IStatefulCapability { EnabledByDefault: true } && Grants(capability, tier, status));

    public async ValueTask<IReadOnlyDictionary<string, DataSwitch>> SwitchesAsync(LambdaDbContext database, long lambdaId, CancellationToken cancellation = default)
    {
        var (tier, decided, switched) = await ReadAsync(database, lambdaId, cancellation);

        return catalog.Installed.OfType<IStatefulCapability>()
                      .ToDictionary(c => c.Id, c =>
                      {
                          var granted = Grants(c.Id, tier, decided.GetValueOrDefault(c.Id));

                          return switched.GetValueOrDefault(c.Id) is { } row
                              ? new DataSwitch(row.Active, row.Changed, granted)
                              : new DataSwitch(IsOn(c.Id, tier, decided.GetValueOrDefault(c.Id), null), null, granted);
                      });
    }

    public async ValueTask<bool> IsOnAsync(LambdaDbContext database, long lambdaId, string capability, CancellationToken cancellation = default)
    {
        var switched = await database.CapabilityActivations.AsNoTracking()
                                     .Where(a => a.LambdaId == lambdaId && a.Capability == capability)
                                     .Select(a => (bool?)a.Active)
                                     .FirstOrDefaultAsync(cancellation);

        if (switched is { } chosen)
        {
            return chosen;
        }

        // what does not come switched on is off until somebody switches it
        if (catalog.Find(capability) is not IStatefulCapability { EnabledByDefault: true })
        {
            return false;
        }

        var tier = await TierOfAsync(database, lambdaId, cancellation);

        var status = await database.CapabilityGrants.AsNoTracking()
                                   .Where(g => g.LambdaId == lambdaId && g.Capability == capability)
                                   .Select(g => (CapabilityGrantStatus?)g.Status)
                                   .FirstOrDefaultAsync(cancellation);

        return IsOn(capability, tier, status, null);
    }

    public async ValueTask<BuildSettings> SettingsOfAsync(LambdaDbContext database, long lambdaId, LambdaTier tier, CancellationToken cancellation = default)
    {
        var decided = await database.CapabilityGrants.AsNoTracking()
                                    .Where(g => g.LambdaId == lambdaId)
                                    .ToDictionaryAsync(g => g.Capability, g => g.Status, cancellation);

        var switched = await database.CapabilityActivations.AsNoTracking()
                                     .Where(a => a.LambdaId == lambdaId)
                                     .ToDictionaryAsync(a => a.Capability, a => a.Active, cancellation);

        var granted = catalog.Installed.Where(c => Grants(c.Id, tier, decided.TryGetValue(c.Id, out var status) ? status : null));

        // as switched, or as it comes - whether it is granted or not: what is
        // built with a capability is only told whether it is off where it
        // has it, and being granted it later builds nothing again for that
        var off = catalog.Installed.OfType<IStatefulCapability>().Where(c => !(switched.TryGetValue(c.Id, out var on) ? on : c.EnabledByDefault));

        return new BuildSettings(granted.Select(c => c.Id), off.Select(c => c.Id));
    }

    /// <remarks>
    /// Not what the lambda keeps from before and may no longer use: a draft
    /// is built with what the lambda may use, so it would never read it.
    /// </remarks>
    public async ValueTask<IReadOnlyList<IStatefulCapability>> ActiveAsync(LambdaDbContext database, long lambdaId, CancellationToken cancellation = default)
    {
        var (tier, decided, switched) = await ReadAsync(database, lambdaId, cancellation);

        return [.. catalog.Installed.OfType<IStatefulCapability>()
                          .Where(c => decided.GetValueOrDefault(c.Id) is var status && Grants(c.Id, tier, status)
                                   && IsOn(c.Id, tier, status, switched.GetValueOrDefault(c.Id)?.Active))];
    }

    public async ValueTask RequireGrantedAsync(long lambdaId, string capability, CancellationToken cancellation = default)
    {
        await using var database = await databases.CreateDbContextAsync(cancellation);

        var tier = await TierOfAsync(database, lambdaId, cancellation);

        var decided = await database.CapabilityGrants.AsNoTracking().FirstOrDefaultAsync(g => g.LambdaId == lambdaId && g.Capability == capability, cancellation);

        if (!Grants(capability, tier, decided?.Status))
        {
            throw LambdaException.Forbidden($"This lambda may not use '{capability}' now, so nothing new is kept in it: what it kept from before can still be read, exported and deleted. "
                                          + Refusal(capability, tier, decided));
        }
    }

    /// <summary>
    /// The tier of a lambda, what was decided about its capabilities and how
    /// it switched those keeping data.
    /// </summary>
    private static async ValueTask<(LambdaTier Tier, Dictionary<string, CapabilityGrantStatus?> Decided, Dictionary<string, CapabilityActivationEntity> Switched)>
        ReadAsync(LambdaDbContext database, long lambdaId, CancellationToken cancellation)
    {
        var tier = await TierOfAsync(database, lambdaId, cancellation);

        var decided = await database.CapabilityGrants.AsNoTracking()
                                    .Where(g => g.LambdaId == lambdaId)
                                    .ToDictionaryAsync(g => g.Capability, g => (CapabilityGrantStatus?)g.Status, cancellation);

        var switched = await database.CapabilityActivations.AsNoTracking()
                                     .Where(a => a.LambdaId == lambdaId)
                                     .ToDictionaryAsync(a => a.Capability, cancellation);

        return (tier, decided, switched);
    }

    /// <remarks>
    /// One that is gone is read as of the tier with the least - it has
    /// nothing to be granted any more.
    /// </remarks>
    private static async ValueTask<LambdaTier> TierOfAsync(LambdaDbContext database, long lambdaId, CancellationToken cancellation)
        => await database.Lambdas.AsNoTracking().Where(l => l.Id == lambdaId).Select(l => (LambdaTier?)l.Tier).FirstOrDefaultAsync(cancellation) ?? LambdaTier.Sandbox;

    #endregion

    #region Reading for a lambda to be

    public BuildSettings SettingsFor(LambdaTier tier)
        => new(catalog.Installed.Where(c => RuleOf(c.Id, tier) == CapabilityRule.Allow).Select(c => c.Id),
               catalog.Installed.OfType<IStatefulCapability>().Where(c => !c.EnabledByDefault).Select(c => c.Id));

    private IReadOnlyDictionary<string, TierRules> Current()
        => _current ?? throw new InvalidOperationException("The rules of the capabilities are read as the platform starts, which it has not.");

    /// <summary>
    /// Reads the rules into memory, before anything is served and after the
    /// limits, which say which tiers have owners to ask.
    /// </summary>
    public async ValueTask LoadAsync(CancellationToken cancellation = default)
    {
        await using var database = await databases.CreateDbContextAsync(cancellation);

        var stored = await database.Settings.AsNoTracking()
                                   .Where(s => s.Key.StartsWith(Prefix))
                                   .ToDictionaryAsync(s => s.Key, s => s.Value, cancellation);

        _current = catalog.Installed.ToDictionary(c => c.Id, c => Read(c, stored));
    }

    private TierRules Read(ICapability capability, Dictionary<string, string> stored)
    {
        var saved = false;

        var rules = new Dictionary<LambdaTier, CapabilityRule>();

        foreach (var tier in TierPolicies.All)
        {
            if (stored.TryGetValue(Key(capability.Id, tier), out var value) && CapabilityRuleNames.TryRead(value, out var rule))
            {
                saved = true;
            }
            else if (options.CapabilityDefaults?.TryGetValue(capability.Id, out var hostDefaults) == true && hostDefaults.TryGetValue(tier, out var hostRule))
            {
                rule = hostRule;
            }
            else
            {
                rule = capability.Info.Defaults?.TryGetValue(tier, out var given) == true ? given : CapabilityRule.Deny;
            }

            rules[tier] = Effective(tier, rule);
        }

        return new TierRules(capability.Id, rules, saved);
    }

    /// <summary>
    /// Ask where nobody could: the installation's own lambdas have no owner,
    /// so what they are not allowed they do not have.
    /// </summary>
    private CapabilityRule Effective(LambdaTier tier, CapabilityRule rule)
        => rule == CapabilityRule.Ask && !limits.PolicyOf(tier).Asks ? CapabilityRule.Deny : rule;

    #endregion

    #region Writing

    public async ValueTask<(TierRules Saved, TierRules Previous)> SaveAsync(string capability, IReadOnlyDictionary<LambdaTier, CapabilityRule> rules,
                                                                          CancellationToken cancellation = default)
    {
        var installed = catalog.Require(capability);

        foreach (var (tier, rule) in rules)
        {
            if (!Enum.IsDefined(rule))
            {
                throw LambdaException.Invalid("A rule is Allow, Ask or Deny.");
            }

            if (rule == CapabilityRule.Ask && !limits.PolicyOf(tier).Asks)
            {
                throw LambdaException.Invalid($"A lambda of the tier {LambdaTierNames.Name(tier)} has nobody who could ask for '{installed.Id}': allow or deny it there.");
            }
        }

        await _turn.WaitAsync(cancellation);

        try
        {
            var current = Current();

            var previous = current[installed.Id];

            var merged = TierPolicies.All.ToDictionary(t => t, t => rules.TryGetValue(t, out var given) ? given : previous.Rules[t]);

            var saved = new TierRules(installed.Id, merged, true);

            // in memory before it is written, as the limits are: the write
            // makes what serving holds about each lambda stale, and what it
            // reads again then has to be what was saved
            _current = new Dictionary<string, TierRules>(current) { [installed.Id] = saved };

            try
            {
                await WriteAsync(installed, saved, previous, cancellation);
            }
            catch
            {
                _current = current;
                throw;
            }

            return (saved, previous);
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>
    /// Writes the rules, and with them what they change of the lambdas of
    /// each tier: the requests a tier that comes to allow a capability
    /// answers, and what a tier that no longer allows it had switched on as
    /// it came.
    /// </summary>
    private async ValueTask WriteAsync(ICapability capability, TierRules rules, TierRules previous, CancellationToken cancellation)
    {
        await using var database = await databases.CreateDbContextAsync(cancellation);

        foreach (var (tier, rule) in rules.Rules)
        {
            var key = Key(rules.Capability, tier);

            var value = CapabilityRuleNames.Name(rule);

            if (await database.Settings.FindAsync([key], cancellation) is { } existing)
            {
                existing.Value = value;
            }
            else
            {
                database.Settings.Add(new SettingEntity { Key = key, Value = value });
            }
        }

        var id = capability.Id;

        var answering = TierPolicies.All.Where(t => Answers(previous.Rules[t], rules.Rules[t])).ToList();

        var answered = answering.Count > 0
            ? await database.CapabilityGrants.Where(g => g.Capability == id && g.Status == CapabilityGrantStatus.Requested && answering.Contains(g.Lambda!.Tier))
                            .ToListAsync(cancellation)
            : [];

        database.CapabilityGrants.RemoveRange(answered);

        var leaving = TierPolicies.All.Where(t => previous.Rules[t] == CapabilityRule.Allow && rules.Rules[t] != CapabilityRule.Allow).ToList();

        // what nothing was decided about had it from its tier, and nobody
        // switched it: switched on as it came, which it is kept as
        var kept = capability is IStatefulCapability { EnabledByDefault: true } && leaving.Count > 0
            ? await database.Lambdas.AsNoTracking()
                            .Where(l => leaving.Contains(l.Tier)
                                     && !database.CapabilityGrants.Any(g => g.LambdaId == l.Id && g.Capability == id)
                                     && !database.CapabilityActivations.Any(a => a.LambdaId == l.Id && a.Capability == id))
                            .Select(l => l.Id)
                            .ToListAsync(cancellation)
            : [];

        database.CapabilityActivations.AddRange(kept.Select(l => new CapabilityActivationEntity { LambdaId = l, Capability = id, Active = true }));

        await database.SaveChangesAsync(cancellation);

        if (answered.Count > 0)
        {
            logger.LogInformation("Answered {Count} requests for capability {Capability} by the rule of tier {Tier}", answered.Count, id,
                                  string.Join(", ", answering.Select(LambdaTierNames.Name)));
        }

        if (kept.Count > 0)
        {
            logger.LogInformation("Kept capability {Capability} switched on as it came for {Count} lambdas of tier {Tier}", id, kept.Count,
                                  string.Join(", ", leaving.Select(LambdaTierNames.Name)));
        }
    }

    public async ValueTask<int> AnswerRequestsAsync(LambdaDbContext database, long lambdaId, LambdaTier from, LambdaTier to, CancellationToken cancellation = default)
    {
        var waiting = await database.CapabilityGrants.Where(g => g.LambdaId == lambdaId && g.Status == CapabilityGrantStatus.Requested)
                                    .ToListAsync(cancellation);

        var answered = waiting.Where(g => Answers(RuleOf(g.Capability, from), RuleOf(g.Capability, to))).ToList();

        database.CapabilityGrants.RemoveRange(answered);

        return answered.Count;
    }

    public async ValueTask KeepDefaultsAsync(LambdaEntity lambda, Func<string, CapabilityGrantStatus?, bool> grantedAfter, CancellationToken cancellation = default)
    {
        var defaults = catalog.Installed.OfType<IStatefulCapability>().Where(c => c.EnabledByDefault).ToList();

        if (defaults.Count == 0)
        {
            return;
        }

        await using var database = await databases.CreateDbContextAsync(cancellation);

        var (tier, decided, switched) = await ReadAsync(database, lambda.Id, cancellation);

        var kept = defaults.Where(c => !switched.ContainsKey(c.Id)
                                    && decided.GetValueOrDefault(c.Id) is var status
                                    && Grants(c.Id, tier, status) && !grantedAfter(c.Id, status))
                           .ToList();

        if (kept.Count == 0)
        {
            return;
        }

        database.CapabilityActivations.AddRange(kept.Select(c => new CapabilityActivationEntity { LambdaId = lambda.Id, Capability = c.Id, Active = true }));

        await database.SaveChangesAsync(cancellation);

        foreach (var capability in kept)
        {
            logger.LogInformation("Kept capability {Capability} of lambda {Lambda} switched on as it came", capability.Id, lambda.PublicKey);
        }
    }

    /// <summary>
    /// Whether a tier whose rule was one and is the other now answers the
    /// requests waiting for a capability there.
    /// </summary>
    /// <remarks>
    /// Only where it comes to allow it. A request in a tier that allowed the
    /// capability already is a lambda asking again after the operator
    /// declined it (see <see cref="Grants"/>), which the operator answers.
    /// </remarks>
    private static bool Answers(CapabilityRule before, CapabilityRule after) => before != CapabilityRule.Allow && after == CapabilityRule.Allow;

    #endregion

    #region Helpers

    /// <summary>
    /// The key a rule is saved under, the tier spelled out so that it never
    /// follows a rename in code.
    /// </summary>
    private static string Key(string capability, LambdaTier tier) => Prefix + capability + "." + tier switch
    {
        LambdaTier.Sandbox => "sandbox",
        LambdaTier.Production => "production",
        LambdaTier.System => "system",
        LambdaTier.Demo => "demo",
        _ => throw new ArgumentOutOfRangeException(nameof(tier))
    };

    #endregion

}
