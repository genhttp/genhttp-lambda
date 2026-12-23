using GenHTTP.Api.Content;
using GenHTTP.Api.Protocol;

using GenHTTP.Lambda.Api.Agents;
using GenHTTP.Lambda.Data.Entities;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Services.Agents;

/// <summary>
/// Hands a run to the agent system: records it, gives it its files, starts it
/// there and begins to follow it.
/// </summary>
/// <remarks>
/// The same for every kind of run, whoever asked for it. The run is recorded
/// before the agent system hears of it, so its first call finds the
/// credential it carries; where the agent system does not take it, all of that
/// is taken back, as if nobody had asked.
/// </remarks>
public sealed class AgentHandOver(AgentRunRecords records, AgentAttachments attachments, AgentContext context, AgentFollower follower,
                                  ILogger<AgentHandOver> logger)
{

    /// <summary>
    /// Hands over a run.
    /// </summary>
    /// <param name="agent">The agent that is to run it</param>
    /// <param name="order">The run and what it comes with</param>
    /// <param name="refund">What to give back where the run was not taken, before the caller is told</param>
    /// <returns>Its place in the agent system's queue</returns>
    /// <exception cref="ProviderException">
    /// Another run of the same lambda or conversation is under way (409), a file
    /// is not there or not taken (400), or the agent did not take the run (400, 503)
    /// </exception>
    public async ValueTask<int> StartAsync(IAgentProvider agent, AgentOrder order, Action? refund = null)
    {
        var run = order.Run;

        try
        {
            await records.CreateAsync(run);
        }
        catch (DbUpdateException)
        {
            // another message about the lambda, or in the conversation, got
            // there first - on another server, or the same one sent twice
            refund?.Invoke();

            throw new ProviderException(ResponseStatus.Conflict, order.Busy);
        }

        AgentAcceptance accepted;

        try
        {
            await attachments.ClaimAsync(agent.Capabilities.Attachments, order.Attachments, run.Id, run.LambdaId);

            accepted = await agent.StartAsync(await context.MakeAsync(order));
        }
        catch (Exception e)
        {
            await records.ReleaseFilesAsync(run.Id);
            await records.DeleteAsync(run.Id);

            // what the agent did not take costs nothing
            refund?.Invoke();

            if (e is AgentRefusedException refused)
            {
                logger.LogWarning("The agent did not take run {Run}: {Reason}", run.Id, refused.Reason);

                throw new ProviderException(refused.Reason == AgentRefusal.Invalid ? ResponseStatus.BadRequest : ResponseStatus.ServiceUnavailable,
                                            refused.Message);
            }

            throw;
        }

        var taken = await records.UpdateAsync(run.Id, r =>
        {
            r.Reference = accepted.Reference;

            if (r.State == AgentRunState.Starting)
            {
                r.State = accepted.Position > 0 ? AgentRunState.Queued : AgentRunState.Working;
                r.Position = accepted.Position;
                r.Started ??= accepted.Position > 0 ? null : DateTime.UtcNow;
            }
        });

        // stopped while it was handed over: the agent system took it all the
        // same, and is told now
        if (taken?.State == AgentRunState.Ended)
        {
            await agent.CancelAsync(new AgentRunHandle(run.Id, accepted.Reference));

            return accepted.Position;
        }

        follower.Follow(taken ?? run);

        return accepted.Position;
    }

}
