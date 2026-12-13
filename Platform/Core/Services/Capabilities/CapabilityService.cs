using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Data;
using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Agents;
using GenHTTP.Lambda.Services.Capabilities.Model;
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
                                      ILambdaLookup lambdas, ILimitsService limits, IAgentJournal journal, ILogger<CapabilityService> logger)
    : ICapabilityService
{
    private const string Missing = "This lambda does not exist (or has been deleted).";

    #region Owner

    public async ValueTask<CapabilityGrantInfo> GetAsync(string privateKey, string capability, CancellationToken cancellation = default)
    {
        var installed = catalog.Require(capability);

        await using var database = await databases.CreateDbContextAsync(cancellation);

        var lambda = await LambdaGuard.RequireAsync(database, privateKey, cancellation);

        return rules.Describe(installed.Id, lambda.Tier, await DecidedAsync(database, lambda.Id, installed.Id, cancellation));
    }

    public async ValueTask<CapabilityGrantInfo> RequestAsync(string privateKey, string capability, string? purpose, VersionAuthor? author = null,
                                                             CancellationToken cancellation = default)
    {
        var installed = catalog.Require(capability);

        var said = VersionInput.Tidy(purpose?.Replace("\r\n", "\n"), ICapabilityService.MaxPurpose)
                ?? throw LambdaException.Invalid($"Say what the lambda needs '{installed.Id}' for{Hint(installed)}. The operator decides on that.");

        // refuses a demo and a blocked lambda, and notes where the change came from
        var id = await lambdas.RequireEditableAsync(privateKey, cancellation);

        await using var database = await databases.CreateDbContextAsync(cancellation);

        var lambda = await database.Lambdas.FirstOrDefaultAsync(l => l.Id == id, cancellation) ?? throw LambdaException.NotFound(Missing);

        var decided = await database.CapabilityGrants.FirstOrDefaultAsync(g => g.LambdaId == id && g.Capability == installed.Id, cancellation);

        if (rules.Grants(installed.Id, lambda.Tier, decided?.Status))
        {
            // there is nothing to wait for: the answer says it may
            return rules.Describe(installed.Id, lambda.Tier, decided);
        }

        if (rules.RuleOf(installed.Id, lambda.Tier) == CapabilityRule.Deny)
        {
            throw LambdaException.Forbidden($"'{installed.Id}' is not offered to lambdas of the tier {LambdaTierNames.Name(lambda.Tier)} here, and cannot be asked for.");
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

        await journal.RecordAsync(author, new AgentEffect(AgentEffectKind.Requested, lambda.Id), CancellationToken.None);

        return rules.Describe(installed.Id, lambda.Tier, decided);
    }

    public async ValueTask<CapabilityGrantInfo> WithdrawAsync(string privateKey, string capability, CancellationToken cancellation = default)
    {
        var installed = catalog.Require(capability);

        var id = await lambdas.RequireEditableAsync(privateKey, cancellation);

        await using var database = await databases.CreateDbContextAsync(cancellation);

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

            decided = null;
        }

        return rules.Describe(installed.Id, lambda.Tier, decided);
    }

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

    private static Task<CapabilityGrantEntity?> DecidedAsync(LambdaDbContext database, long lambdaId, string capability, CancellationToken cancellation)
        => database.CapabilityGrants.AsNoTracking().FirstOrDefaultAsync(g => g.LambdaId == lambdaId && g.Capability == capability, cancellation);

    private static string Hint(ICapability capability)
        => capability.Info.RequestHint is { Length: > 0 } hint ? $" - {char.ToLowerInvariant(hint[0])}{hint[1..].TrimEnd('.')}" : string.Empty;

    #endregion

}
