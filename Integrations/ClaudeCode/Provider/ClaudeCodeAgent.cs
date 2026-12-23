using GenHTTP.Lambda.Api;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

using GenHTTP.Lambda.Api.Agents;

using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Integrations.ClaudeCode.Provider;

/// <summary>
/// Speaks to the runner of the platform's own agent (<c>docker/claude-code/builder.mjs</c>):
/// hands it runs, follows them and stops them.
/// </summary>
/// <remarks>
/// <para>
/// The runner keeps its jobs in memory and runs each in a throwaway
/// container of its own, Claude Code with the platform's MCP and nothing
/// else; its health says what it can do (<see cref="RunnerHealth"/>), and
/// that is what this offers. A runner of this protocol streams what its runs
/// do; one from before is asked how a run is getting on every so often, and
/// what it answers is told as the events it stands for
/// (<see cref="RunnerSnapshots"/>). Either way the platform is pushed the
/// events, and an older runner goes on working after the platform was
/// upgraded - as a newer one goes on working for an older platform, whose
/// routes it still answers.
/// </para>
/// <para>
/// The runner is configured with where each installation it builds for is,
/// and connects a run there whatever it is told - so this hands it neither
/// the platform's addresses nor which header carries the credential, which
/// it knows. What it is handed is never logged: it carries the editor key
/// and the credential.
/// </para>
/// </remarks>
internal sealed class ClaudeCodeAgent : IAgentProvider, IAgentTaskProvider
{

    /// <summary>
    /// How a job is written for the runner: the words as they are, rather
    /// than every letter outside ASCII as six characters of an escape.
    /// </summary>
    /// <remarks>
    /// The runner takes a body of a bounded size, and a request in Japanese
    /// with the conversation before it came to several times that once
    /// escaped, and was dropped.
    /// </remarks>
    private static readonly JsonSerializerOptions Sent = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>How long the panel waits for the runner to say how it is.</summary>
    private static readonly TimeSpan HealthTimeout = TimeSpan.FromSeconds(3);

    /// <summary>How long what the runner said of itself is taken as it is before it is asked again.</summary>
    private static readonly TimeSpan HealthAge = TimeSpan.FromMinutes(1);

    private readonly HttpClient _calls;

    private readonly HttpClient _streams;

    private readonly Uri _url;

    private readonly TimeSpan _poll;

    private readonly ILogger _logger;

    private volatile RunnerHealth? _health;

    private DateTime _asked;

    private int _asking;

    public ClaudeCodeAgent(Uri url, string? token, TimeSpan poll, ILogger logger)
    {
        _url = url;
        _poll = poll;
        _logger = logger;

        // a run is minutes of work, but every call here either starts one,
        // stops one or asks after it, and those are instant
        _calls = new HttpClient { BaseAddress = url, Timeout = TimeSpan.FromSeconds(20) };

        // what a run does is streamed for as long as it runs
        _streams = new HttpClient { BaseAddress = url, Timeout = Timeout.InfiniteTimeSpan };

        if (token != null)
        {
            _calls.DefaultRequestHeaders.Add("X-Agent-Token", token);
            _streams.DefaultRequestHeaders.Add("X-Agent-Token", token);
        }
    }

    #region Describing it

    /// <summary>
    /// Asks the runner what it can do, once; one that does not answer now is
    /// asked again later, and keeps nothing from starting.
    /// </summary>
    public async ValueTask PrepareAsync(CancellationToken cancellation = default)
    {
        await RefreshAsync(cancellation);
    }

    public IntegrationInfo Describe() => new(IntegrationKind.Agent, "Claude Code runner",
                                             [
                                                 new IntegrationDetail("Runner", _url.ToString().TrimEnd('/')),
                                                 new IntegrationDetail("Protocol", (_health?.Protocol ?? 1).ToString(CultureInfo.InvariantCulture))
                                             ]);

    /// <remarks>
    /// The agent reads the guide like any other client; it adds nothing to it.
    /// </remarks>
    public string? Guide(GuideContext context) => null;

    public AgentCapabilities Capabilities
    {
        get
        {
            var health = Health();

            var v2 = health.Protocol >= 2;

            // whoever runs the models: Anthropic, unless the runner builds on another API
            var (provider, host) = ProviderOf(health);

            var destinations = new List<AgentDestination>
            {
                new(provider, host,
                    "What was asked, the conversation before it and the files attached, the platform's guide, and whatever the agent reads through the platform - the app's code, documentation, records and logs - to run the model on.")
            };

            if (health.Web != AgentWebScope.None)
            {
                destinations.Add(new AgentDestination("Web sites", health.Web == AgentWebScope.Any ? "any public site" : "the sites a request names",
                                                      health.Web == AgentWebScope.Any
                                                          ? "Requests for their pages, GET and HEAD only, made by the runner's proxy - to addresses the agent chooses, which may carry words of what was asked, as a search does."
                                                          : "Requests for their pages, GET and HEAD only, made by the runner's proxy; what was asked is not sent there."));
            }

            if (health.Searches)
            {
                destinations.Add(new AgentDestination($"{provider}'s web search", host, "What the agent searches the web for."));
            }

            return new AgentCapabilities(
                new AgentDisclosure("Claude Code", provider, destinations),
                RunnerCatalog.Options(health.Models?.Keys.ToList(), health.Efforts, health.Labels),
                v2 ? health.Attachments : null,
                v2 && health.Files,
                new AgentWebAccess(health.Web, health.Searches,
                                   health.Web == AgentWebScope.None ? null : "GET and HEAD only, to public addresses, made by the runner's proxy"),
                Cancels: true,
                Asks: v2 && health.Asks,
                new AgentLimitSupport(v2, v2, new AgentLimits(TimeSpan.FromSeconds(health.Timeout ?? 600), health.MaxTurns ?? 60)),
                Operates: v2 && health.Operates);
        }
    }

    /// <summary>
    /// Who runs the models the runner builds on, and at which address -
    /// Anthropic, where a runner from before says nothing.
    /// </summary>
    private static (string Name, string Host) ProviderOf(RunnerHealth health)
        => (health.Provider is { Length: > 0 } name ? name : "Anthropic",
            health.ProviderHost is { Length: > 0 } host ? host : "api.anthropic.com");

    /// <summary>
    /// What the runner said of itself last, asked again in the background
    /// once it is old - so reading it never waits for the runner.
    /// </summary>
    private RunnerHealth Health()
    {
        if (DateTime.UtcNow - _asked > HealthAge && Interlocked.Exchange(ref _asking, 1) == 0)
        {
            // asked beside the request that read it, which does not wait for it
#pragma warning disable RS0030
            _ = Task.Run(async () =>
            {
                try
                {
                    await RefreshAsync(CancellationToken.None);
                }
                finally
                {
                    Interlocked.Exchange(ref _asking, 0);
                }
            });
#pragma warning restore RS0030
        }

        return _health ?? RunnerHealth.Unreachable;
    }

    private async ValueTask<RunnerHealth> RefreshAsync(CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);

        timeout.CancelAfter(HealthTimeout);

        RunnerHealth health;

        try
        {
            using var response = await _calls.GetAsync("health", timeout.Token);

            health = response.IsSuccessStatusCode ? RunnerHealth.Of(await ReadNodeAsync(response, timeout.Token)) : RunnerHealth.Unreachable;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !cancellation.IsCancellationRequested)
        {
            health = RunnerHealth.Unreachable;
        }

        _asked = DateTime.UtcNow;

        // one that answered once is offered as it was while it does not answer,
        // rather than as one that can do nothing
        if (health.Reachable || _health == null)
        {
            _health = health;
        }

        return health;
    }

    /// <summary>Default attachment policy for app tasks before health is first received.</summary>
    private static readonly AgentAttachmentPolicy DefaultTaskAttachments = new(
        [
            "image/png", "image/jpeg", "image/gif", "image/webp", "text/*", "application/json", "application/pdf",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            "application/vnd.openxmlformats-officedocument.presentationml.presentation",
            "application/vnd.oasis.opendocument.text",
            "application/vnd.oasis.opendocument.spreadsheet",
            "application/vnd.oasis.opendocument.presentation"
        ],
        10 * 1024 * 1024,
        5);

    /// <summary>
    /// Always exposed when configured: support for app tasks is a property of
    /// the integration rather than transient runner reachability at startup.
    /// </summary>
    public IAgentTaskProvider? Tasks => this;

    public AgentTaskCapabilities TaskCapabilities
    {
        get
        {
            var health = Health();

            var options = RunnerCatalog.Options(health.Models?.Keys.ToList(), health.Efforts, health.Labels);
            var modelOpt = options.FirstOrDefault(o => o.Name == RunnerCatalog.Model);
            var effortOpt = options.FirstOrDefault(o => o.Name == RunnerCatalog.Effort);

            var defaultModel = health.TaskDefaultModel
                ?? (modelOpt?.Value("sonnet") != null ? "sonnet" : modelOpt?.Default ?? "sonnet");
            var defaultEffort = health.TaskDefaultEffort
                ?? (effortOpt?.Value("medium") != null ? "medium" : effortOpt?.Default ?? "medium");

            // a task reaches neither the platform nor the web: only what the
            // app's code hands it goes to whoever runs the model
            var (provider, host) = ProviderOf(health);

            return new AgentTaskCapabilities(
                health.TaskAttachments ?? DefaultTaskAttachments,
                health.TaskReturnsFiles,
                health.TaskStructuredOutput,
                new AgentLimitSupport(true, true, new AgentLimits(TimeSpan.FromSeconds(health.TaskTimeout ?? 120), health.TaskMaxTurns ?? 10)),
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    [RunnerCatalog.Model] = defaultModel,
                    [RunnerCatalog.Effort] = defaultEffort
                },
                new AgentDisclosure("Claude Code", provider,
                [
                    new AgentDestination(provider, host,
                                         "What the app's code asks - its instructions, the words it passes on and the files it attaches - to run the model on. Tasks reach no web site and no search.")
                ]));
        }
    }

    public async ValueTask<AgentLoad> LoadAsync(CancellationToken cancellation = default)
    {
        var health = await RefreshAsync(cancellation);

        if (!health.Reachable)
        {
            return AgentLoad.Unreachable;
        }

        var (provider, host) = ProviderOf(health);

        var facts = new List<IntegrationDetail>
        {
            new("Models at", $"{provider} ({host})"),
            new("Signs in with", health.SignsInWith switch
            {
                "subscription" => "a Claude subscription",
                "api-key" => "an API key",
                "token" => "a token",
                _ => "nothing - every run fails to sign in"
            })
        };

        if (health.Cli is { } cli)
        {
            facts.Add(new IntegrationDetail("Claude Code", cli));
        }

        foreach (var (name, model) in health.Models ?? new Dictionary<string, string>())
        {
            facts.Add(new IntegrationDetail($"Model {name}", model));
        }

        if (health.Installations is { } installations)
        {
            facts.Add(new IntegrationDetail("Installations", installations.ToString(CultureInfo.InvariantCulture)));
        }

        // beside the builds, which they neither wait for nor count among
        if (health.Operates)
        {
            facts.Add(new IntegrationDetail("For the operator", $"{health.OperatorRunning.ToString(CultureInfo.InvariantCulture)} running, {health.OperatorQueued.ToString(CultureInfo.InvariantCulture)} waiting"));
        }

        // a runner from before several builds ran at once does not say, and runs one
        return new AgentLoad(true, health.Concurrency, health.Running, health.Queued, facts);
    }

    #endregion

    #region Runs

    public async ValueTask<AgentAcceptance> StartAsync(AgentRun run, CancellationToken cancellation = default)
    {
        // which protocol the run is handed over in decides how it is followed
        // for good, so it is asked rather than taken from an old answer
        var health = _health is { } known && DateTime.UtcNow - _asked < HealthAge ? known : await RefreshAsync(cancellation);

        var v2 = health.Protocol >= 2;

        var operates = run.Task == AgentTask.Operate;

        // a runner from before would take it for a build, or for nothing it knows
        if (operates && !(v2 && health.Operates))
        {
            throw new AgentRefusedException(AgentRefusal.Unavailable, "The agent does not work for the operator, or is not answering. Try again in a moment.");
        }

        var tag = run.Lambda is { } lambda ? TagOf(lambda.EditorKey) : null;

        run.Options.TryGetValue(RunnerCatalog.Model, out var model);
        run.Options.TryGetValue(RunnerCatalog.Effort, out var effort);

        var job = new JsonObject
        {
            ["prompt"] = run.Message,
            ["model"] = model,
            ["effort"] = effort,
            // a runner from before knows a run without a clock only as this
            ["unbounded"] = run.Limits.Unbounded,
            ["ticket"] = run.Access.Credential,
            // what a runner of this release files the job under; one from
            // before files it under an id of its own, which it answers with
            ["run"] = run.Id
        };

        if (run.Lambda is { } target)
        {
            job["key"] = target.EditorKey;
            job["lambda"] = tag;
            job["deploy"] = target.PutOnline;
            job["before"] = target.Online;
            job["feature"] = target.Draft;

            if (run.Conversation.Count > 0)
            {
                job["history"] = History(run.Conversation);
            }
        }

        job["language"] = run.Audience.Language;

        if (v2)
        {
            job["protocol"] = 2;
            job["run"] = run.Id;
            job["view"] = run.Audience.View == AgentView.Simple ? "simple" : "full";
            job["installation"] = run.Audience.Installation switch
            {
                AgentInstallationKind.Public => "public",
                AgentInstallationKind.Enterprise => "enterprise",
                _ => "home"
            };
            job["installationName"] = run.Audience.InstallationName;
            // none is 0: left out, the runner would give a run its own
            job["timeout"] = run.Limits.Time is { } time ? (int)time.TotalSeconds : 0;
            job["maxTurns"] = run.Limits.Steps ?? 0;
            job["attachments"] = new JsonArray([.. run.Attachments.Select(a => (JsonNode)new JsonObject
            {
                ["id"] = a.Id,
                ["name"] = a.Name,
                ["type"] = a.MediaType,
                ["size"] = a.Size,
                ["earlier"] = a.Earlier
            })]);

            if (run.Lambda == null && run.Conversation.Count > 0)
            {
                job["history"] = History(run.Conversation);
            }

            if (run.Continues is { } continues)
            {
                job["continues"] = new JsonObject
                {
                    ["kind"] = continues.Kind switch
                    {
                        AgentContinuationKind.Answer => "answer",
                        AgentContinuationKind.Unblocked => "unblocked",
                        _ => "retry"
                    },
                    ["asked"] = continues.Asked,
                    ["question"] = continues.Question,
                    ["done"] = continues.Done
                };
            }
        }

        try
        {
            // what the runner may reach for the operator, it knows itself: where
            // the endpoint is, it takes from its configuration like the other
            using var response = await _calls.PostAsJsonAsync(operates ? "operate" : "build", job, Sent, cancellation);

            var body = await ReadNodeAsync(response, cancellation);

            if (!response.IsSuccessStatusCode)
            {
                var said = body?["error"] is JsonValue error && error.TryGetValue<string>(out var message) ? message : "The agent would not take that.";

                throw new AgentRefusedException(response.StatusCode switch
                {
                    HttpStatusCode.BadRequest => AgentRefusal.Invalid,
                    HttpStatusCode.ServiceUnavailable or HttpStatusCode.Conflict or HttpStatusCode.TooManyRequests => AgentRefusal.Busy,
                    _ => AgentRefusal.Unavailable
                }, said);
            }

            var id = body?["id"] is JsonValue taken && taken.TryGetValue<string>(out var named) ? named : run.Id;

            var position = body?["queued"] is JsonValue place && place.TryGetValue<int>(out var queued) ? queued : 1;

            return new AgentAcceptance(Math.Max(0, position), ReferenceOf(v2, id, tag));
        }
        catch (HttpRequestException e)
        {
            _logger.LogWarning(e, "Failed to reach the agent's runner");

            throw new AgentRefusedException(AgentRefusal.Unavailable, "The agent is not answering. Try again in a moment.", e);
        }
        catch (TaskCanceledException e) when (!cancellation.IsCancellationRequested)
        {
            // a runner of this protocol may have taken the run and answered
            // too late: it is followed by the platform's id, and is lost
            // where the runner knows nothing of it - rather than left working
            // for nobody
            if (v2)
            {
                _logger.LogWarning("The agent's runner did not answer in time for run {Run}; following it all the same", run.Id);

                return new AgentAcceptance(1, ReferenceOf(true, run.Id, tag));
            }

            throw new AgentRefusedException(AgentRefusal.Unavailable, "The agent is not answering. Try again in a moment.", e);
        }
    }

    /// <remarks>
    /// A run is followed in the protocol it was handed over in, which its
    /// reference says - never in what the runner says now: the two number
    /// what they tell differently.
    /// </remarks>
    public IAsyncEnumerable<AgentEvent> FollowAsync(AgentRunHandle run, long after, CancellationToken cancellation = default)
        => Split(run).Streamed ? StreamAsync(run, after, cancellation) : PollAsync(run, after, cancellation);

    /// <summary>
    /// What a runner of this protocol streams of a run, line by line, as it
    /// happens.
    /// </summary>
    private async IAsyncEnumerable<AgentEvent> StreamAsync(AgentRunHandle run, long after, [EnumeratorCancellation] CancellationToken cancellation)
    {
        var (id, _, _) = Split(run);

        using var request = new HttpRequestMessage(HttpMethod.Get, $"build/{id}/events?after={after.ToString(CultureInfo.InvariantCulture)}");

        using var response = await _streams.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            yield return new AgentEnded(long.MaxValue, DateTimeOffset.UtcNow, AgentEnding.Lost);
            yield break;
        }

        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellation);

        using var reader = new StreamReader(stream, Encoding.UTF8);

        while (await reader.ReadLineAsync(cancellation) is { } line)
        {
            if (line.Length == 0)
            {
                continue;
            }

            JsonNode? parsed;

            try
            {
                parsed = JsonNode.Parse(line);
            }
            catch (JsonException)
            {
                continue;
            }

            if (RunnerEvents.Of(parsed) is { } happened)
            {
                yield return happened;

                if (happened is AgentEnded)
                {
                    yield break;
                }
            }
        }
    }

    /// <summary>
    /// What a runner from before answers of a run, asked every so often until
    /// it ended - told as the events it stands for, each once.
    /// </summary>
    private async IAsyncEnumerable<AgentEvent> PollAsync(AgentRunHandle run, long after, [EnumeratorCancellation] CancellationToken cancellation)
    {
        var (id, _, _) = Split(run);

        var told = after;

        while (!cancellation.IsCancellationRequested)
        {
            using var response = await _calls.GetAsync($"build/{id}", cancellation);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                yield return new AgentEnded(long.MaxValue, DateTimeOffset.UtcNow, AgentEnding.Lost);
                yield break;
            }

            response.EnsureSuccessStatusCode();

            var job = await ReadNodeAsync(response, cancellation);

            if (job != null)
            {
                foreach (var happened in RunnerSnapshots.EventsOf(job, DateTimeOffset.UtcNow))
                {
                    if (happened.Sequence <= told)
                    {
                        continue;
                    }

                    told = happened.Sequence;

                    yield return happened;

                    if (happened is AgentEnded)
                    {
                        yield break;
                    }
                }
            }

            await Task.Delay(_poll, cancellation);
        }
    }

    public async ValueTask<bool> CancelAsync(AgentRunHandle run, CancellationToken cancellation = default)
    {
        var (id, tag, _) = Split(run);

        try
        {
            using var response = await _calls.DeleteAsync($"build/{id}?lambda={tag}", cancellation);

            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException)
        {
            throw new AgentRefusedException(AgentRefusal.Unavailable, "The agent is not answering.");
        }
    }

    #endregion

    #region App Tasks

    public async IAsyncEnumerable<AgentTaskEvent> ExecuteTaskAsync(AgentTaskRequest request, [EnumeratorCancellation] CancellationToken cancellation = default)
    {
        request.Options.TryGetValue(RunnerCatalog.Model, out var model);
        request.Options.TryGetValue(RunnerCatalog.Effort, out var effort);

        var body = new JsonObject
        {
            ["id"] = request.Id,
            ["prompt"] = request.Prompt,
            ["systemPrompt"] = request.SystemPrompt,
            ["outputSchema"] = request.OutputSchema,
            ["model"] = string.IsNullOrWhiteSpace(model) ? null : model,
            ["effort"] = string.IsNullOrWhiteSpace(effort) ? null : effort,
            ["timeout"] = request.Limits.Time is { } time ? Math.Max(1, (int)Math.Ceiling(time.TotalSeconds)) : null,
            ["maxTurns"] = request.Limits.Steps is { } steps and > 0 ? steps : null,
            ["scope"] = request.Scope
        };

        if (request.Attachments.Count > 0)
        {
            body["attachments"] = new JsonArray([.. request.Attachments.Select(a => (JsonNode)new JsonObject
            {
                ["name"] = a.Name,
                ["mediaType"] = a.MediaType,
                ["content"] = Convert.ToBase64String(a.Content.Span)
            })]);
        }

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, "task")
        {
            Content = JsonContent.Create(body, options: Sent)
        };

        HttpResponseMessage? response = null;
        AgentTaskCompleted? immediateFailure = null;
        var cancelled = false;

        try
        {
            response = await _streams.SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, cancellation);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            cancelled = true;
            immediateFailure = new AgentTaskCompleted(DateTimeOffset.UtcNow, AgentTaskOutcome.Cancelled, [], "The task was cancelled.");
        }
        catch (HttpRequestException)
        {
            _logger.LogWarning("Failed to reach the agent runner for task {Task}", request.Id);
            immediateFailure = new AgentTaskCompleted(DateTimeOffset.UtcNow, AgentTaskOutcome.Unavailable, [], "The agent service is temporarily unavailable.");
        }
        catch (TaskCanceledException)
        {
            immediateFailure = new AgentTaskCompleted(DateTimeOffset.UtcNow, AgentTaskOutcome.Unavailable, [], "The agent service did not respond in time.");
        }

        if (cancelled)
        {
            await CancelTaskQuietlyAsync(request.Id);
        }

        if (immediateFailure != null || response == null)
        {
            yield return immediateFailure ?? new AgentTaskCompleted(DateTimeOffset.UtcNow, AgentTaskOutcome.Unavailable, [], "The agent service is temporarily unavailable.");
            yield break;
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await ReadNodeAsync(response, CancellationToken.None);
                var errorText = errorBody?["error"] is JsonValue err && err.TryGetValue<string>(out var msg) ? msg : null;

                var outcome = response.StatusCode switch
                {
                    HttpStatusCode.ServiceUnavailable or HttpStatusCode.TooManyRequests or HttpStatusCode.Conflict => AgentTaskOutcome.Busy,
                    HttpStatusCode.BadRequest => AgentTaskOutcome.Failed,
                    _ => AgentTaskOutcome.Unavailable
                };

                var sanitized = outcome switch
                {
                    AgentTaskOutcome.Busy => "The agent runner is currently busy. Try again shortly.",
                    AgentTaskOutcome.Failed => errorText ?? "The task request was rejected.",
                    _ => "The agent service is temporarily unavailable."
                };

                yield return new AgentTaskCompleted(DateTimeOffset.UtcNow, outcome, [], sanitized);
                yield break;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellation);
            using var reader = new StreamReader(stream, Encoding.UTF8);

            while (true)
            {
                string? line = null;
                AgentTaskCompleted? readFailure = null;
                var readCancelled = false;

                try
                {
                    line = await reader.ReadLineAsync(cancellation);
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
                {
                    readCancelled = true;
                    readFailure = new AgentTaskCompleted(DateTimeOffset.UtcNow, AgentTaskOutcome.Cancelled, [], "The task was cancelled.");
                }
                catch (IOException)
                {
                    readFailure = new AgentTaskCompleted(DateTimeOffset.UtcNow, AgentTaskOutcome.Unavailable, [], "Lost connection to the agent service.");
                }

                if (readCancelled)
                {
                    await CancelTaskQuietlyAsync(request.Id);
                }

                if (readFailure != null)
                {
                    yield return readFailure;
                    yield break;
                }

                if (line == null)
                {
                    break;
                }

                if (line.Length == 0)
                {
                    continue;
                }

                JsonNode? parsed;

                try
                {
                    parsed = JsonNode.Parse(line);
                }
                catch (JsonException)
                {
                    continue;
                }

                if (RunnerTaskEvents.Of(parsed) is { } happened)
                {
                    yield return happened;

                    if (happened is AgentTaskCompleted)
                    {
                        yield break;
                    }
                }
            }

            yield return new AgentTaskCompleted(DateTimeOffset.UtcNow, AgentTaskOutcome.Unavailable, [], "The agent stream ended before producing a result.");
        }
    }

    private async ValueTask CancelTaskQuietlyAsync(string taskId)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            using var _ = await _calls.DeleteAsync($"task/{Uri.EscapeDataString(taskId)}", timeout.Token);
        }
        catch (Exception)
        {
            // best effort alongside closing the HTTP stream
        }
    }

    #endregion

    #region Helpers

    private static JsonArray History(IReadOnlyList<AgentTurn> conversation)
        => [.. conversation.Select(t => (JsonNode)new JsonObject { ["prompt"] = t.Message, ["reply"] = t.Reply })];

    /// <summary>
    /// What the platform keeps of a run handed over: the runner's id of it,
    /// the tag it filed a change under, and - for a runner of this protocol,
    /// which is followed by streaming - a mark saying so.
    /// </summary>
    private static string ReferenceOf(bool streamed, string id, string? tag)
        => $"{(streamed ? Streaming : "")}{id}{(tag != null ? "|" + tag : "")}";

    private const string Streaming = "2:";

    /// <summary>
    /// The runner's id of a run, the tag it filed a change under and whether it
    /// is streamed, as the reference keeps them. A run without a reference yet
    /// - stopped as it is handed over - is the platform's id, which a runner of
    /// this protocol files it under.
    /// </summary>
    private static (string Id, string Tag, bool Streamed) Split(AgentRunHandle run)
    {
        var reference = run.Reference ?? Streaming + run.Id;

        var streamed = reference.StartsWith(Streaming, StringComparison.Ordinal);

        if (streamed)
        {
            reference = reference[Streaming.Length..];
        }

        var bar = reference.IndexOf('|', StringComparison.Ordinal);

        return bar < 0 ? (reference, "", streamed) : (reference[..bar], reference[(bar + 1)..], streamed);
    }

    /// <summary>
    /// What the runner files the changes of a lambda under, so that one runs
    /// at a time: a number, as it takes one, that stands for the lambda's
    /// editor key - which does not change when its address does.
    /// </summary>
    private static string TagOf(string editorKey)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(editorKey));

        var number = BitConverter.ToUInt64(hash, 0) & 0x00FF_FFFF_FFFF_FFFF;

        return number.ToString(CultureInfo.InvariantCulture);
    }

    private static async ValueTask<JsonNode?> ReadNodeAsync(HttpResponseMessage response, CancellationToken cancellation)
    {
        try
        {
            return JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellation));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public ValueTask DisposeAsync()
    {
        _calls.Dispose();
        _streams.Dispose();

        return ValueTask.CompletedTask;
    }

    #endregion

}
