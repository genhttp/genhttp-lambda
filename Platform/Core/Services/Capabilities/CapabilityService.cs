using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Configuration;
using GenHTTP.Lambda.Data;
using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Infrastructure;
using GenHTTP.Lambda.Services.Agents;
using GenHTTP.Lambda.Services.Capabilities.Model;
using GenHTTP.Lambda.Services.Data;
using GenHTTP.Lambda.Services.Deployment.Model;
using GenHTTP.Lambda.Services.Meta;
using GenHTTP.Lambda.Services.Meta.Model;
using GenHTTP.Lambda.Services.Settings;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// Keeps what was decided about the capabilities of single lambdas, and
/// changes it as their owners ask and the operator decides.
/// </summary>
/// <remarks>
/// Only a decision is a row: nothing is written for what a tier allows
/// anyway, and taking a request back removes it, so the lambda is left with
/// its tier's rule.
/// </remarks>
public sealed class CapabilityService(IDbContextFactory<LambdaDbContext> databases, ICapabilityCatalog catalog, ICapabilityRules rules,
                                      ILambdaLookup lambdas, ILambdaVersioning versions, ILimitsService limits, IDataService data, LambdaOptions options,
                                      IAgentJournal journal,
                                      ILogger<CapabilityService> logger)
    : ICapabilityService
{
    private const string Missing = "This lambda does not exist (or has been deleted).";

    #region Offered

    public IReadOnlyList<CapabilityDescription> Offered => [.. catalog.Installed.Where(c => rules.IsOffered(c.Id)).Select(c => Describe(c, null))];

    public CapabilityDescription Read(string capability, string origin)
    {
        var installed = Require(capability);

        return Describe(installed, installed.Guide(new CapabilityGuideContext(LambdaSource.EntryName, $"{options.PublicUrl ?? origin}/")));
    }

    #endregion

    #region Owner

    public async ValueTask<IReadOnlyList<CapabilityStanding>> DescribeAsync(string privateKey, string? feature = null, int? version = null,
                                                                            IReadOnlyList<VersionFile>? files = null, CancellationToken cancellation = default)
    {
        LambdaEntity lambda;

        Dictionary<string, CapabilityGrantEntity> decided;

        await using (var database = await databases.CreateDbContextAsync(cancellation))
        {
            lambda = await LambdaGuard.RequireAsync(database, privateKey, cancellation);

            decided = await database.CapabilityGrants.AsNoTracking()
                                    .Where(g => g.LambdaId == lambda.Id)
                                    .ToDictionaryAsync(g => g.Capability, cancellation);
        }

        // switched on or off, and measured - in the copy of a feature, where one is named
        var kept = (await data.ListAsync(privateKey, feature, cancellation)).ToDictionary(d => d.Kind);

        // what the code uses: a version's read once, a feature's as it is now -
        // parsing it, for connecting, is long work
        var used = files != null
            ? await Offload.Run(() => CapabilityUse.UsedBy(catalog.Installed, LambdaSource.Compiled(files)), cancellation)
            : version != null ? versions.GetFacts(lambda.Id, version).Capabilities : null;

        return [.. catalog.Installed.Select(c => Stand(c, lambda.Tier, decided.GetValueOrDefault(c.Id), kept.GetValueOrDefault(c.Id), used?.Contains(c.Id)))
                                    .OfType<CapabilityStanding>()];
    }

    public async ValueTask<CapabilityGrantInfo> GetAsync(string privateKey, string capability, CancellationToken cancellation = default)
    {
        var installed = Require(capability);

        await using var database = await databases.CreateDbContextAsync(cancellation);

        var lambda = await LambdaGuard.RequireAsync(database, privateKey, cancellation);

        return rules.Describe(installed.Id, lambda.Tier, await DecidedAsync(database, lambda.Id, installed.Id, cancellation));
    }

    public async ValueTask<CapabilityStanding> EnableAsync(string privateKey, string capability, VersionAuthor? author = null, CancellationToken cancellation = default)
    {
        var installed = Require(capability);

        // refuses a demo and a blocked lambda, and notes where the change came from
        var id = await lambdas.RequireEditableAsync(privateKey, cancellation);

        await using (var database = await databases.CreateDbContextAsync(cancellation))
        {
            var lambda = await database.Lambdas.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id, cancellation) ?? throw LambdaException.NotFound(Missing);

            var decided = await DecidedAsync(database, id, installed.Id, cancellation);

            if (!rules.Grants(installed.Id, lambda.Tier, decided?.Status))
            {
                throw LambdaException.Forbidden(NotGranted(installed, lambda.Tier, decided));
            }
        }

        // one that keeps no data is used as soon as it is granted: there is
        // nothing to switch
        if (installed is IStatefulCapability stateful && await data.SwitchAsync(id, stateful, true, cancellation))
        {
            await journal.RecordAsync(author, new AgentEffect(AgentEffectKind.Enabled, id, Name: installed.Id), CancellationToken.None);
        }

        return await StandingAsync(privateKey, installed, CancellationToken.None);
    }

    /// <remarks>
    /// Whether the lambda may use it is not asked: what it kept is its
    /// owner's to delete, whatever was decided since.
    /// </remarks>
    public async ValueTask<CapabilityStanding> DisableAsync(string privateKey, string capability, CancellationToken cancellation = default)
    {
        var installed = Require(capability);

        if (installed is not IStatefulCapability stateful)
        {
            throw LambdaException.Conflict($"'{installed.Id}' keeps no data, so there is nothing to switch off. To give it up, take back what was allowed.");
        }

        var id = await lambdas.RequireEditableAsync(privateKey, cancellation);

        await data.SwitchAsync(id, stateful, false, cancellation);

        return await StandingAsync(privateKey, installed, CancellationToken.None);
    }

    public async ValueTask<CapabilityStanding> RequestAsync(string privateKey, string capability, string? purpose, VersionAuthor? author = null,
                                                            CancellationToken cancellation = default)
    {
        var installed = Require(capability);

        var said = VersionInput.Tidy(purpose?.Replace("\r\n", "\n"), ICapabilityService.MaxPurpose)
                ?? throw LambdaException.Invalid($"Say what the lambda needs '{installed.Id}' for{Hint(installed)}. The operator decides on that.");

        // refuses a demo and a blocked lambda, and notes where the change came from
        var id = await lambdas.RequireEditableAsync(privateKey, cancellation);

        await using (var database = await databases.CreateDbContextAsync(cancellation))
        {
            var lambda = await database.Lambdas.FirstOrDefaultAsync(l => l.Id == id, cancellation) ?? throw LambdaException.NotFound(Missing);

            var decided = await database.CapabilityGrants.FirstOrDefaultAsync(g => g.LambdaId == id && g.Capability == installed.Id, cancellation);

            // there is nothing to wait for where it may be used: the answer says so
            if (!rules.Grants(installed.Id, lambda.Tier, decided?.Status))
            {
                if (rules.RuleOf(installed.Id, lambda.Tier) == CapabilityRule.Deny)
                {
                    throw LambdaException.Forbidden($"'{installed.Id}' is not offered to lambdas of the tier {LambdaTierNames.Name(lambda.Tier)} here, and cannot be asked for.{Elsewhere(installed, lambda.Tier)}");
                }

                if (decided == null)
                {
                    decided = new CapabilityGrantEntity { LambdaId = id, Capability = installed.Id, Status = CapabilityGrantStatus.Requested, Changed = DateTime.UtcNow };
                    database.CapabilityGrants.Add(decided);
                }
                else if (decided.Status != CapabilityGrantStatus.Requested)
                {
                    // asked anew: it waits from now, and what was said about the
                    // last request does not answer this one
                    decided.Status = CapabilityGrantStatus.Requested;
                    decided.Changed = DateTime.UtcNow;
                    decided.Note = null;
                }

                decided.Purpose = said;

                await database.SaveChangesAsync(cancellation);

                logger.LogInformation("Requested capability {Capability} for lambda {Lambda}", installed.Id, lambda.PublicKey);

                await journal.RecordAsync(author, new AgentEffect(AgentEffectKind.Requested, lambda.Id, Name: installed.Id), CancellationToken.None);
            }
        }

        return await StandingAsync(privateKey, installed, CancellationToken.None);
    }

    public async ValueTask<CapabilityStanding> WithdrawAsync(string privateKey, string capability, CancellationToken cancellation = default)
    {
        var installed = Require(capability);

        var id = await lambdas.RequireEditableAsync(privateKey, cancellation);

        await using (var database = await databases.CreateDbContextAsync(cancellation))
        {
            var lambda = await database.Lambdas.FirstOrDefaultAsync(l => l.Id == id, cancellation) ?? throw LambdaException.NotFound(Missing);

            var decided = await database.CapabilityGrants.FirstOrDefaultAsync(g => g.LambdaId == id && g.Capability == installed.Id, cancellation);

            // a decline stays: taking it back would undo the operator's decision
            if (decided?.Status is CapabilityGrantStatus.Requested or CapabilityGrantStatus.Allowed)
            {
                var previous = decided.Status;

                database.CapabilityGrants.Remove(decided);

                await database.SaveChangesAsync(cancellation);

                if (previous == CapabilityGrantStatus.Allowed)
                {
                    logger.LogInformation("Gave up capability {Capability} of lambda {Lambda}", installed.Id, lambda.PublicKey);
                }
                else
                {
                    logger.LogInformation("Withdrew request for capability {Capability} of lambda {Lambda}", installed.Id, lambda.PublicKey);
                }
            }
        }

        return await StandingAsync(privateKey, installed, CancellationToken.None);
    }

    #endregion

    #region Standing

    /// <summary>
    /// Where one capability stands for a lambda, as it is now.
    /// </summary>
    private async ValueTask<CapabilityStanding> StandingAsync(string privateKey, ICapability capability, CancellationToken cancellation)
    {
        LambdaTier tier;

        CapabilityGrantEntity? decided;

        await using (var database = await databases.CreateDbContextAsync(cancellation))
        {
            var lambda = await LambdaGuard.RequireAsync(database, privateKey, cancellation);

            tier = lambda.Tier;
            decided = await DecidedAsync(database, lambda.Id, capability.Id, cancellation);
        }

        var kept = capability is IStatefulCapability ? await data.GetAsync(privateKey, capability.Id, cancellation) : null;

        return Stand(capability, tier, decided, kept, null, always: true)!;
    }

    /// <summary>
    /// Where a capability stands for a lambda of the given tier, with what
    /// was decided about it and - for one keeping data - what it keeps.
    /// </summary>
    /// <remarks>
    /// One no tier offers is left out, as it is of what agents are told -
    /// unless the lambda has it anyway: allowed, asked for, declined, or
    /// switched on and holding data from before.
    /// </remarks>
    /// <param name="always">Whether to describe it even then</param>
    private CapabilityStanding? Stand(ICapability capability, LambdaTier tier, CapabilityGrantEntity? decided, DataStoreInfo? kept, bool? uses,
                                      bool always = false)
    {
        var status = decided?.Status;

        var on = kept?.Enabled == true;

        if (!always && status == null && !on && !rules.IsOffered(capability.Id))
        {
            return null;
        }

        var stateful = capability is IStatefulCapability;

        var rule = rules.RuleOf(capability.Id, tier);

        var state = rules.Grants(capability.Id, tier, status)
            ? stateful && !on ? CapabilityState.Available : CapabilityState.Active
            : status switch
            {
                CapabilityGrantStatus.Requested => CapabilityState.Pending,
                CapabilityGrantStatus.Declined => CapabilityState.Denied,
                _ => rule == CapabilityRule.Ask ? CapabilityState.Requestable : CapabilityState.Unavailable
            };

        IReadOnlyList<LambdaTier> elsewhere = state == CapabilityState.Unavailable ? OfferedIn(capability, tier) : [];

        return new CapabilityStanding(capability.Id, capability.Info, state, rule, stateful, kept, status, decided?.Changed, decided?.Purpose,
                                      decided?.Note, elsewhere, uses);
    }

    /// <summary>
    /// The tiers whose lambdas may use a capability or ask for it, but the given one.
    /// </summary>
    private List<LambdaTier> OfferedIn(ICapability capability, LambdaTier but)
        => [.. limits.TiersWhere(p => !p.ReadOnly).Where(t => t != but && rules.RuleOf(capability.Id, t) != CapabilityRule.Deny)];

    /// <summary>
    /// What a lambda that may not use a capability is told, asking to switch it on.
    /// </summary>
    private string NotGranted(ICapability capability, LambdaTier tier, CapabilityGrantEntity? decided) => decided?.Status switch
    {
        CapabilityGrantStatus.Requested => $"'{capability.Id}' was asked for and waits for the operator: switch it on once it is allowed.",
        CapabilityGrantStatus.Declined => $"The operator declined '{capability.Id}' for this lambda{(decided.Note is { } note ? $": {note}" : ".")} Its owner may ask again with request_capability.",
        _ when rules.RuleOf(capability.Id, tier) == CapabilityRule.Ask
            => $"'{capability.Id}' needs the operator's permission in the tier {LambdaTierNames.Name(tier)}: ask with request_capability, saying what it is for{Hint(capability)}.",
        _ => $"'{capability.Id}' is not offered to lambdas of the tier {LambdaTierNames.Name(tier)} here.{Elsewhere(capability, tier)}"
    };

    /// <summary>
    /// Which other tiers have a capability, as a sentence - or nothing where none does.
    /// </summary>
    private string Elsewhere(ICapability capability, LambdaTier tier)
        => OfferedIn(capability, tier) is { Count: > 0 } tiers
            ? $" Lambdas of the tier {string.Join(" or ", tiers.Select(LambdaTierNames.Name))} may have it, which the operator assigns."
            : string.Empty;

    /// <summary>
    /// A capability as the installation offers it.
    /// </summary>
    private CapabilityDescription Describe(ICapability capability, string? guide)
        => new(capability.Id, capability.Info, capability is IStatefulCapability, (capability as IStatefulCapability)?.EnabledByDefault,
               limits.TiersWhere(p => !p.ReadOnly).ToDictionary(t => t, t => rules.RuleOf(capability.Id, t)), guide);

    #endregion

    #region Operator

    public async ValueTask<CapabilityGrantInfo> DecideAsync(string privateKey, string capability, bool allow, string? note, CancellationToken cancellation = default)
    {
        var installed = catalog.Require(capability);

        await using var database = await databases.CreateDbContextAsync(cancellation);

        var lambda = await LambdaGuard.RequireAsync(database, privateKey, cancellation);

        if (limits.PolicyOf(lambda.Tier).ReadOnly)
        {
            throw LambdaException.Forbidden($"'{lambda.PublicKey}' is a demo, which the installation keeps: it has what its tier allows, and there is nothing to decide.");
        }

        // nothing about a blocked lambda changes but its block
        LambdaGuard.EnsureUnblocked(lambda);

        var decided = await database.CapabilityGrants.FirstOrDefaultAsync(g => g.LambdaId == lambda.Id && g.Capability == installed.Id, cancellation);

        var wanted = allow ? CapabilityGrantStatus.Allowed : CapabilityGrantStatus.Declined;

        // what its tier allows may be declined as well: it is a grant of the
        // lambda's, which the tier only starts it with
        if (!allow && decided?.Status != CapabilityGrantStatus.Requested && !rules.Grants(installed.Id, lambda.Tier, decided?.Status))
        {
            throw LambdaException.Conflict($"Nothing was asked for '{lambda.PublicKey}', and '{installed.Id}' is not allowed: there is nothing to decline.");
        }

        var said = VersionInput.Tidy(note?.Replace("\r\n", "\n"), ICapabilityService.MaxNote);

        if (decided == null)
        {
            decided = new CapabilityGrantEntity { LambdaId = lambda.Id, Capability = installed.Id, Status = wanted, Changed = DateTime.UtcNow, Note = said };
            database.CapabilityGrants.Add(decided);
        }
        else if (decided.Status != wanted || decided.Note != said)
        {
            if (decided.Status != wanted)
            {
                decided.Status = wanted;
                decided.Changed = DateTime.UtcNow;
            }

            decided.Note = said;
        }
        else
        {
            return rules.Describe(installed.Id, lambda.Tier, decided);
        }

        await database.SaveChangesAsync(cancellation);

        if (allow)
        {
            logger.LogInformation("Allowed capability {Capability} for lambda {Lambda}", installed.Id, lambda.PublicKey);
        }
        else
        {
            logger.LogInformation("Declined capability {Capability} for lambda {Lambda}", installed.Id, lambda.PublicKey);
        }

        return rules.Describe(installed.Id, lambda.Tier, decided);
    }

    public async ValueTask<IReadOnlyList<CapabilityGrantListing>> ListAsync(string? capability = null, CancellationToken cancellation = default)
    {
        var only = capability != null ? catalog.Require(capability).Id : null;

        await using var database = await databases.CreateDbContextAsync(cancellation);

        var listed = await database.CapabilityGrants.AsNoTracking()
                                   .Where(g => g.Status == CapabilityGrantStatus.Requested || g.Status == CapabilityGrantStatus.Allowed)
                                   .Where(g => only == null || g.Capability == only)
                                   .Join(database.Lambdas.AsNoTracking(), g => g.LambdaId, l => l.Id, (g, l) => new { Grant = g, Lambda = l })
                                   .ToListAsync(cancellation);

        // what is no longer installed is not listed: there is nothing to
        // decide about it until it is back
        var installed = listed.Where(l => catalog.Find(l.Grant.Capability) != null).ToList();

        // the ones waiting first, the longest waiting at the top; then what
        // was allowed, the newest first, to be looked at again
        return [.. installed.Where(l => l.Grant.Status == CapabilityGrantStatus.Requested).OrderBy(l => l.Grant.Changed)
                            .Concat(installed.Where(l => l.Grant.Status == CapabilityGrantStatus.Allowed).OrderByDescending(l => l.Grant.Changed))
                            .Select(l => new CapabilityGrantListing(l.Lambda.Id, l.Lambda.PublicKey, LambdaTierNames.Name(l.Lambda.Tier), l.Lambda.ActiveVersion,
                                                                    l.Lambda.Blocked, rules.Describe(l.Grant.Capability, l.Lambda.Tier, l.Grant)))];
    }

    #endregion

    #region Helpers

    /// <summary>
    /// An installed capability, as an owner or an agent names it.
    /// </summary>
    /// <remarks>
    /// Refused naming only those some tier offers: one disabled everywhere is
    /// left out of what they are told. Named, it is still read - a lambda may
    /// have it from before - and the operator's doors name every one.
    /// </remarks>
    private ICapability Require(string capability)
        => catalog.Find(capability)
        ?? throw LambdaException.NotFound($"There is no capability called '{capability}'. There is: {string.Join(", ", catalog.Installed.Where(c => rules.IsOffered(c.Id)).Select(c => c.Id))}.");

    private static Task<CapabilityGrantEntity?> DecidedAsync(LambdaDbContext database, long lambdaId, string capability, CancellationToken cancellation)
        => database.CapabilityGrants.AsNoTracking().FirstOrDefaultAsync(g => g.LambdaId == lambdaId && g.Capability == capability, cancellation);

    private static string Hint(ICapability capability)
        => capability.Info.RequestHint is { Length: > 0 } hint ? $" - {char.ToLowerInvariant(hint[0])}{hint[1..].TrimEnd('.')}" : string.Empty;

    #endregion

}
