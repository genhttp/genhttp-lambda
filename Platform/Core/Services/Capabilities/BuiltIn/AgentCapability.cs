using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Capabilities.Agent;
using GenHTTP.Lambda.Services.Deployment;
using GenHTTP.Lambda.Services.Deployment.Compilation;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// Built-in stateless capability exposing AI agent task execution to deployed
/// lambdas as <c>Agent</c> (<see cref="ILambdaAgent"/>), backed by the
/// installation's <c>IAgentProvider.Tasks</c>.
/// </summary>
/// <remarks>
/// Conditionally installed only when the configured agent integration exposes
/// <c>Tasks != null</c>. Stateless: active immediately once granted, with no
/// switch-on or delete-data lifecycle.
/// </remarks>
public sealed class AgentCapability(AgentTaskExecutor executor) : ICapability
{

    public string Id => CapabilityIds.Agent;

    public CapabilityInfo Info { get; } = new(
        "Agent",
        "Executing AI agent tasks from the lambda's code - text, structured JSON, and files - backed by the installation's agent.",
        "AI assistant",
        "Your app runs AI tasks on the server, once whoever runs this site allowed it.",
        "What the lambda uses AI tasks for, who triggers them, and expected daily volume.",
        BuiltIn: true,
        Defaults: new Dictionary<LambdaTier, CapabilityRule>
        {
            [LambdaTier.Sandbox] = CapabilityRule.Ask,
            [LambdaTier.Production] = CapabilityRule.Allow,
            [LambdaTier.System] = CapabilityRule.Deny,
            [LambdaTier.Demo] = CapabilityRule.Deny
        }
    );

    public CapabilityCompilation Compilation { get; } = new(
        [],
        ["GenHTTP.Lambda.Capabilities.Agent"],
        // the contract and what it takes and returns are in the assembly of
        // the contracts every lambda is handed: claimed, they are refused to
        // a lambda that may not use the agent
        new CapabilitySurface([], [], [], new CapabilityClaim(["GenHTTP.Lambda.Capabilities.Agent"], [], []), [],
                              "what the installation's agent is asked, and how often - a visitor's words included, where it hands them on"),
        new CapabilityBinding(LambdaSurface.Agent, typeof(ILambdaAgent))
    );

    public CapabilityExport Export => BuiltInExports.Agent;

    /// <summary>
    /// Compact section placed inline in <c>platform_guide</c> to stay within
    /// the 28 KB single-tool-result budget, pointing agents to
    /// <c>read_capability("agent")</c> for full signatures and examples.
    /// </summary>
    internal const string PlatformGuideSummary =
        "Offline AI tasks via `Agent` (`AskAsync`, `AskAsync<T>`, `RunAsync`; stateless, auto-imported). " +
        "Stream over SSE/WebSockets (HTTP routes time out ~15s), keep visitor input in `prompt` and rules in `systemPrompt`, " +
        "handle all `AgentResultStatus` values (daily quota, 1 active task/lambda). " +
        "Call `read_capability(\"agent\")` for full signatures and C# examples.";

    public string Guide(CapabilityGuideContext context) => """
        Run AI tasks from the lambda via `Agent` (`ILambdaAgent`, namespace `GenHTTP.Lambda.Capabilities.Agent`, imported automatically when granted; no extra `using` needed). Stateless: active as soon as granted.

        Contract:
        - `ValueTask<AgentResult> AskAsync(string prompt, string? systemPrompt = null, CancellationToken cancellation = default)`
        - `ValueTask<AgentResult<T>> AskAsync<T>(string prompt, string? systemPrompt = null, CancellationToken cancellation = default)`
        - `ValueTask<AgentResult> RunAsync(AgentRequest request, IProgress<AgentProgress>? progress = null, CancellationToken cancellation = default)`
        - `ValueTask<AgentResult<T>> RunAsync<T>(AgentRequest request, IProgress<AgentProgress>? progress = null, CancellationToken cancellation = default)`
        - `AgentRequest(string Prompt, string? SystemPrompt = null, IReadOnlyList<AgentInputFile>? Attachments = null, string? OutputSchema = null, TimeSpan? Timeout = null)`
        - `AgentInputFile(string Name, string MediaType, ReadOnlyMemory<byte> Content)`
        - `AgentProgress(AgentProgressState State, int? QueuePosition = null)` where `AgentProgressState` is `Queued`, `Running`, `Waiting`
        - `AgentResultStatus`: `Completed`, `Declined`, `TimedOut`, `QuotaExceeded`, `Busy`, `Unavailable`, `Cancelled`, `Failed`
        - `AgentElement` subtypes: `TextElement(string Text)`, `ObjectElement(JsonData Value, string? Name = null)` with `T? Read<T>()`, `FileElement(string Name, string MediaType, ReadOnlyMemory<byte> Content, string? Description = null)`
        - `AgentResult`: `Succeeded`, `Status`, `Text`, `Files`, `Objects`, `Elements`, `Error`, `Read<T>()`
        - `AgentResult<T>`: `Succeeded`, `Status`, `Value`, `Text`, `Files`, `Objects`, `Elements`, `Error`

        Rules:
        - Ordinary HTTP routes have a ~15s execution timeout, while AI tasks can take 10-60s. Stream live progress and results over SSE (`EventSource.Create().Generator(...)`) or WebSockets — never poll.
        - Always put app instructions in `systemPrompt` and untrusted visitor input in `prompt`. Never concatenate visitor input into `systemPrompt`.
        - Tasks run offline (no web search or web fetch). Model, effort, daily quota, and concurrency (1 active task per lambda) are governed centrally.
        - Always check `result.Succeeded` and handle every `AgentResultStatus` cleanly in UI (`QuotaExceeded`, `Busy`, `Declined`, `TimedOut`, `Unavailable`, `Cancelled`, `Failed`).

        Simple text call:
        ```csharp
        return Inline.Create().Post("summarize", async (AskInput input) =>
        {
            var reply = await Agent.AskAsync(input.Text, "Summarize in two clear sentences.");
            return new TextReply(reply.Succeeded, reply.Status.ToString(), reply.Text, reply.Error);
        });

        public sealed record AskInput(string Text);
        public sealed record TextReply(bool Ok, string Status, string? Text, string? Error);
        ```

        Typed structured output (plain record, no attributes needed):
        ```csharp
        return Inline.Create().Post("analyze", async (NotesInput input) =>
        {
            var typed = await Agent.AskAsync<Summary>(input.Notes, "Extract a title, 3 bullets, and a 1-5 sentiment score.");
            return new SummaryReply(typed.Succeeded, typed.Status.ToString(), typed.Value, typed.Error);
        });

        public sealed record NotesInput(string Notes);
        public sealed record Summary(string Title, string[] Bullets, int SentimentScore);
        public sealed record SummaryReply(bool Ok, string Status, Summary? Value, string? Error);
        ```

        Attachments and output files:
        ```csharp
        return Inline.Create().Post("clean-csv", async (CsvInput input) =>
        {
            var req = new AgentRequest(
                Prompt: "Analyze the attached CSV and produce a cleaned report.csv plus a short explanation.",
                SystemPrompt: "Return a cleaned CSV via return_file and a brief summary.",
                Attachments: [new AgentInputFile("input.csv", "text/csv", Encoding.UTF8.GetBytes(input.Csv))],
                Timeout: TimeSpan.FromSeconds(60)
            );
            var res = await Agent.RunAsync(req);
            var files = res.Files.Select(f => new FileSummary(f.Name, f.MediaType, f.Content.Length)).ToArray();
            return new CsvReply(res.Succeeded, res.Text, files);
        });

        public sealed record CsvInput(string Csv);
        public sealed record FileSummary(string Name, string MediaType, int Size);
        public sealed record CsvReply(bool Ok, string? Text, FileSummary[] Files);
        ```

        Streaming progress over SSE (recommended for browser UI; use `Agent.RunAsync<T>(...)` for typed structured output with progress):
        ```csharp
        return Layout.Create().Add("ask", EventSource.Create().Generator(async connection =>
        {
            var prompt = connection.Request.Header.Query.GetEntry("prompt") ?? "";
            var channel = System.Threading.Channels.Channel.CreateUnbounded<AgentProgress>();
            var progress = new Progress<AgentProgress>(p => channel.Writer.TryWrite(p));
            var task = Agent.RunAsync(new AgentRequest(prompt, "Be concise."), progress, connection.Aborted).AsTask();
            _ = task.ContinueWith(_ => channel.Writer.TryComplete());
            await foreach (var p in channel.Reader.ReadAllAsync())
            {
                await connection.DataAsync(new ProgressEvent(p.State.ToString(), p.QueuePosition), "progress");
            }
            var result = await task;
            await connection.DataAsync(new DoneEvent(result.Succeeded, result.Status.ToString(), result.Text, result.Error), "done");
        }));

        public sealed record ProgressEvent(string State, int? Position);
        public sealed record DoneEvent(bool Ok, string Status, string? Text, string? Error);
        ```
        """;

    public object? Bind(DataScope scope) => new LambdaAgentBinding(scope.LambdaId, executor);

}
