using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Data;
using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Agents;
using GenHTTP.Lambda.Services.Analytics;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Deployment;
using GenHTTP.Lambda.Services.Hosting;
using GenHTTP.Lambda.Services.Optimization;
using GenHTTP.Lambda.Services.Problems;
using GenHTTP.Lambda.Services.QuietHours;
using GenHTTP.Lambda.Services.Showcase;
using GenHTTP.Lambda.Services.Storage;
using GenHTTP.Lambda.Services.Telemetry;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Services.Meta;

/// <summary>
/// Removes a lambda and everything that hangs on it: its rows, its files,
/// its database, and what the caches remember of it.
/// </summary>
/// <remarks>
/// One place for it, because a lambda goes away two ways - its owner deletes
/// it, or the sweep finds it abandoned - and both have to leave nothing behind.
/// So it is seen through once begun, whoever asked and however they fare: a
/// lambda whose row went and whose data stayed behind would hold its data for
/// nobody, and nothing here takes a token to be cancelled with.
/// </remarks>
public sealed class LambdaRemoval(IDeploymentService deployments, ITelemetryService telemetry, LambdaHistory history, ICapabilityCatalog capabilities,
                                  IShowcaseService showcases, IDomainRegistry domains, IStorageService storage, IAnalyticsStore analytics,
                                  IQuietHoursService quietHours, IOptimizationService optimization, IAgentJournal agents, IProblemService problems,
                                  IProblemReporter reporter, ILogger<LambdaRemoval> logger)
{

    public async ValueTask RemoveAsync(LambdaDbContext database, LambdaEntity lambda)
    {
        // with every preview of its features, which go with it
        deployments.EvictAll(lambda.Id);

        // a deleted lambda takes its numbers with it rather than leaving a row
        // in the activity list that nothing can be looked up from any more
        telemetry.ForgetLambda(lambda.Id);

        await history.RecordAsync(database, lambda, LambdaEvent.Deleted);

        // the key cascades in the schema, but only where the connection has
        // foreign keys switched on - said here so it does not depend on that
        await database.Activations.Where(a => a.LambdaId == lambda.Id).ExecuteDeleteAsync();

        // its entry and its picture, wherever the files are kept
        await showcases.ForgetAsync(lambda.Id);

        await database.CapabilityActivations.Where(a => a.LambdaId == lambda.Id).ExecuteDeleteAsync();

        await database.CapabilityGrants.Where(g => g.LambdaId == lambda.Id).ExecuteDeleteAsync();

        await database.Features.Where(f => f.LambdaId == lambda.Id).ExecuteDeleteAsync();

        // what its owner asked the agent and attached, and what came back -
        // the files first, wherever they are kept, then the records of them
        await agents.ForgetAsync(lambda.Id);

        var runs = database.AgentRuns.Where(r => r.LambdaId == lambda.Id).Select(r => r.Id);

        await database.AgentRunEvents.Where(e => runs.Contains(e.RunId)).ExecuteDeleteAsync();
        await database.AgentFiles.Where(f => f.LambdaId == lambda.Id || (f.RunId != null && runs.Contains(f.RunId))).ExecuteDeleteAsync();
        await database.AgentRuns.Where(r => r.LambdaId == lambda.Id).ExecuteDeleteAsync();

        database.Lambdas.Remove(lambda);

        await database.SaveChangesAsync();

        // what went wrong with it is over, and what is left of it - data that
        // cannot be removed - is still read by the key it had
        await problems.DetachAsync(lambda.Id);

        // its data, wherever each capability keeps it, with the copies of its
        // features - once the lambda is gone, so a removal that fails before
        // leaves its data with it. One that fails is logged, a problem of the
        // operator's, and keeps no other from deleting its own: nothing could
        // ask again for a lambda that is gone.
        foreach (var capability in capabilities.Installed.OfType<IStatefulCapability>())
        {
            try
            {
                await capability.DeleteAllAsync(lambda.Id);
            }
            catch (Exception e)
            {
                logger.LogError(e, "Failed to delete the data of capability {Capability} of deleted lambda {Lambda}", capability.Id, lambda.PublicKey);

                // the operator's to remove by hand, and to resolve once done
                reporter.Notice(ProblemNotices.LambdaData(capability.Id, lambda.Id, lambda.PublicKey, e.Message));
            }
        }

        if (lambda.Domain != null)
        {
            await domains.ReloadAsync();
        }

        await storage.DeleteAsync(lambda.Id);

        // what its owner counted of its visitors goes with it
        await analytics.ForgetAsync(lambda.Id);

        // and what the platform counted and did for itself, whose rows refer
        // to no lambda, since the installation's are none
        await quietHours.ForgetAsync(lambda.Id);

        await optimization.ForgetAsync(lambda.Id);
    }

}
