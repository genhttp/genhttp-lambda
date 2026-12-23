using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;

using GenHTTP.Api.Content;
using GenHTTP.Api.Protocol;

using GenHTTP.Lambda.Api.Agents;
using GenHTTP.Lambda.Configuration;
using GenHTTP.Lambda.Data;
using GenHTTP.Lambda.Data.Entities;

using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Services.Agents;

/// <summary>
/// Hands what the operator writes to the installation's agent (see
/// <see cref="IAssistantService"/>).
/// </summary>
/// <remarks>
/// Beside <see cref="AgentService"/> rather than in it: another door, other
/// rules on who may ask and what it costs - nobody's allowance - and a run
/// that belongs to a conversation instead of to a lambda. What a run is made
/// of they share: <see cref="AgentHandOver"/> starts it,
/// <see cref="AgentFollower"/> takes what the agent system tells,
/// <see cref="AgentOutcome"/> reads what came of it.
/// </remarks>
public sealed class AssistantService(AgentGate gate, AgentRunRecords records, AgentAttachments attachments, AgentHandOver handOver, AgentFollower follower,
                                     AgentOutcome outcome, AgentSignals signals, LambdaOptions options, ILogger<AssistantService> logger,
                                     IAgentProvider? provider = null) : IAssistantService
{

    /// <summary>
    /// How often the records are read again for a listener although nothing
    /// was heard of the run: another server of the installation may follow it,
    /// and its signals do not reach this one.
    /// </summary>
    private static readonly TimeSpan Elsewhere = TimeSpan.FromSeconds(3);

    private const int LongestTitle = 120;

    private volatile bool _tools;

    #region What there is

    public bool Available => _tools && options.Administrable && provider is { Capabilities.Operates: true };

    public void ToolsServed() => _tools = true;

    public AssistantOffer Offer()
    {
        var capabilities = Require().Capabilities;

        return new AssistantOffer(AgentInput.LongestOperatorPrompt,
                                  capabilities.Attachments is { } taken
                                      ? new AttachmentPolicy(taken.MediaTypes, Math.Min(taken.MaxBytes, AgentAttachments.LongestFile), taken.MaxCount)
                                      : null,
                                  capabilities.ReturnsFiles, capabilities.Asks);
    }

    private IAgentProvider Require()
        => Available ? provider! : throw new ProviderException(ResponseStatus.NotFound, "This installation has no assistant: its agent does not work for the operator, or it has none.");

    #endregion

    #region Conversations

    public async ValueTask<IReadOnlyList<AssistantConversationListing>> ListAsync(int take, CancellationToken cancellation = default)
    {
        Require();

        var runs = await records.ConversationsAsync(take, cancellation);

        return [.. runs.GroupBy(r => r.Conversation!)
                       .Select(c =>
                       {
                           var newest = c.First();

                           return new AssistantConversationListing(c.Key, TitleOf(c.Last().Prompt), c.Count(), newest.Created, AgentOutcome.StateOf(newest),
                                                                   newest.Ending == AgentEnding.Asked);
                       })
                       .OrderByDescending(c => c.Updated)];
    }

    private static string TitleOf(string prompt)
    {
        var line = string.Join(' ', prompt.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        return line.Length > LongestTitle ? line[..LongestTitle] + "…" : line;
    }

    public async ValueTask<AssistantConversation> ReadAsync(string conversation, CancellationToken cancellation = default)
    {
        Require();

        var runs = await RunsOfAsync(conversation, cancellation);

        var shown = new List<AssistantRun>();

        foreach (var run in runs)
        {
            shown.Add(await outcome.AssistantAsync(run, cancellation));
        }

        return new AssistantConversation(runs[0].Conversation!, shown);
    }

    private async ValueTask<IReadOnlyList<AgentRunEntity>> RunsOfAsync(string conversation, CancellationToken cancellation)
    {
        var runs = Guid.TryParse(conversation, out var id) ? await records.OfConversationAsync(id.ToString("D"), cancellation) : [];

        return runs.Count > 0 ? runs : throw new ProviderException(ResponseStatus.NotFound, "There is no such conversation any more.");
    }

    #endregion

    #region Asking and stopping

    public async ValueTask<(string Conversation, AssistantRun Run)> AskAsync(string? conversation, AssistantAsk ask)
    {
        var agent = Require();

        var previous = string.IsNullOrWhiteSpace(conversation) ? null : (await RunsOfAsync(conversation, CancellationToken.None))[^1];

        if (previous is { State: not AgentRunState.Ended })
        {
            throw new ProviderException(ResponseStatus.Conflict, Busy);
        }

        var continuation = ContinuationOf(previous, ask);

        // tried again without a word: what it was asked then, so nobody types it twice
        var prompt = continuation == AgentContinuationKind.Retry ? previous!.Prompt : AgentInput.OperatorPrompt(ask.Prompt);

        var choice = gate.ResolveOperator(agent.Capabilities);

        var (credential, hash) = AgentCredentials.Issue();

        var id = Guid.NewGuid().ToString("D");

        var run = new AgentRunEntity
        {
            Id = id,
            Kind = AgentRunKind.Operate,
            Conversation = previous?.Conversation ?? id,
            State = AgentRunState.Starting,
            Prompt = prompt,
            Options = StoredOptions.Write(choice.Options),
            View = EditorView.Full,
            Continues = continuation == null ? null : previous!.Id,
            Continuation = continuation,
            Position = 1,
            TimeLimit = choice.Limits.Time is { } time ? (int)time.TotalSeconds : null,
            StepLimit = choice.Limits.Steps,
            Ticket = hash,
            Created = DateTime.UtcNow
        };

        await handOver.StartAsync(agent, new AgentOrder(run, credential, ask.Attachments, Previous: previous, Busy: Busy));

        return (run.Conversation, await outcome.AssistantAsync(await records.GetAsync(id) ?? run));
    }

    private const string Busy = "The assistant is still at work in this conversation. Wait for it, stop it, or begin another.";

    /// <summary>
    /// Why the next message carries on from the last run: it answers a
    /// question, or is one more try at what did not finish. Any other is the
    /// next of the conversation, which the agent is handed either way.
    /// </summary>
    private static AgentContinuationKind? ContinuationOf(AgentRunEntity? previous, AssistantAsk ask)
    {
        if (previous == null)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(ask.Prompt))
        {
            return previous.Ending is AgentEnding.Completed or AgentEnding.Asked or AgentEnding.Declined ? null : AgentContinuationKind.Retry;
        }

        return previous.Ending == AgentEnding.Asked ? AgentContinuationKind.Answer : null;
    }

    /// <remarks>
    /// Over in the records first, which is what its credential is checked
    /// against: from here on every door refuses it, whether the agent system
    /// answers or not. Then the agent system is told - and again by whoever
    /// follows the run, where it did not hear.
    /// </remarks>
    public async ValueTask<AssistantRun> StopAsync(string conversation)
    {
        var agent = Require();

        var current = (await RunsOfAsync(conversation, CancellationToken.None))[^1];

        if (current.State != AgentRunState.Ended)
        {
            await follower.EndAsync(current.Id, AgentEnding.Cancelled, "Stopped by the operator.");

            try
            {
                await agent.CancelAsync(new AgentRunHandle(current.Id, current.Reference));
            }
            catch (Exception e)
            {
                logger.LogWarning(e, "Failed to tell the agent that run {Run} is over", current.Id);
            }
        }

        return await outcome.AssistantAsync(await records.GetAsync(current.Id) ?? current);
    }

    public async IAsyncEnumerable<AssistantRun?> FollowAsync(string conversation, [EnumeratorCancellation] CancellationToken cancellation = default)
    {
        Require();

        var id = (await RunsOfAsync(conversation, cancellation))[^1].Id;

        string? last = null;

        var quiet = Stopwatch.StartNew();

        while (!cancellation.IsCancellationRequested)
        {
            var next = signals.NextOfRun(id);

            var current = await records.GetAsync(id, cancellation);

            if (current == null)
            {
                yield break;
            }

            var shown = await outcome.AssistantAsync(current, cancellation);

            // how long it works changes by itself, which the page counts itself
            var said = JsonSerializer.Serialize(shown with { Seconds = 0 }, AgentRunRecords.Format);

            if (said != last)
            {
                last = said;
                quiet.Restart();

                yield return shown;
            }
            else if (quiet.Elapsed > AgentSignals.Patience)
            {
                quiet.Restart();

                yield return null;
            }

            if (current.State == AgentRunState.Ended)
            {
                yield break;
            }

            try
            {
                await next.WaitAsync(Elsewhere, cancellation);
            }
            catch (TimeoutException)
            {
                // read again: another server may have recorded something
            }
        }
    }

    #endregion

    #region Files

    public async ValueTask<RunFile> AttachAsync(string? name, string? type, ReadOnlyMemory<byte> content, CancellationToken cancellation = default)
    {
        var file = await attachments.AttachAsync(Require().Capabilities.Attachments, name, type, content, cancellation);

        logger.LogInformation("Received attachment {File} name '{Name}' type {Type} size {Size} sha256 {Sha256} by operator", file.Id, file.Name, file.MediaType,
                              file.Size, file.Sha256);

        return AgentAttachments.Show(file);
    }

    public async ValueTask<(RunFile File, byte[] Content)?> ReadFileAsync(string? id, CancellationToken cancellation = default)
    {
        Require();

        // a file of somebody's build is not one of these, whoever asks
        return await attachments.ReadAsync(id, cancellation) is { } read && read.File.RunId is { } run
               && await records.GetAsync(run, cancellation) is { Kind: AgentRunKind.Operate }
            ? (AgentAttachments.Show(read.File), read.Content)
            : null;
    }

    #endregion

}
