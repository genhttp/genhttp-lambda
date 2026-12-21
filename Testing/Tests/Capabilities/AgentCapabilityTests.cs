using System.IO.Compression;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Agents;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Capabilities.Agent;
using GenHTTP.Lambda.Data;
using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Rest.Model;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Deployment.Model;
using GenHTTP.Lambda.Services.Guide;
using GenHTTP.Lambda.Services.UsageReports;
using GenHTTP.Lambda.Tests.Infrastructure;

using GenHTTP.Testing;

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GenHTTP.Lambda.Tests.Capabilities;

/// <summary>
/// End-to-end acceptance tests for the built-in <c>agent</c> capability:
/// conditional installation, tier defaults, compile gate, guide verification,
/// export stub, streaming task execution, structured output, quotas,
/// concurrency, operator controls, telemetry, and content privacy.
/// </summary>
[TestClass]
public sealed class AgentCapabilityTests
{

    private static readonly Regex CSharpFence = new("```csharp\\s*\\r?\\n([\\s\\S]*?)\\r?\\n```", RegexOptions.Compiled);

    /// <summary>
    /// Verifies conditional installation (<c>Tasks != null</c>, independent of live
    /// runner reachability at startup), Cloud vs. Community default tier rules,
    /// operator rule overrides, and graceful degradation when removed.
    /// </summary>
    [TestMethod]
    public async Task AgentCapabilityInstallsConditionallyWithEditionDefaultsAndDegradesGracefully()
    {
        // Without an agent integration, `agent` is not installed.
        await using (var withoutAgent = await LambdaFixture.CreateAsync())
        {
            Assert.IsFalse(CatalogOf(withoutAgent).Installed.Any(c => c.Id == CapabilityIds.Agent), "absent without an agent provider");
        }

        // With an agent provider that does not expose Tasks, `agent` is not installed.
        var noTasks = new FakeAgentProvider { SupportsTasks = false };
        await using (var withoutTasks = await LambdaFixture.CreateWithAgentAsync(noTasks))
        {
            Assert.IsFalse(CatalogOf(withoutTasks).Installed.Any(c => c.Id == CapabilityIds.Agent), "absent when Tasks == null");
        }

        // With Tasks != null and runner UNREACHABLE at startup, `agent` is STILL installed
        // (and Cloud defaults apply: Production=Ask, Sandbox/System/Demo=Deny).
        var unreachable = new FakeAgentProvider { SupportsTasks = true, Reachable = false };
        await using (var cloud = await LambdaFixture.CreateWithAgentAsync(unreachable, LambdaFixture.WithPanel))
        {
            Assert.IsTrue(CatalogOf(cloud).Installed.Any(c => c.Id == CapabilityIds.Agent), "installed even when runner is unreachable at startup");
            Assert.AreEqual(CapabilityRule.Deny, cloud.Rules.RuleOf(CapabilityIds.Agent, LambdaTier.Sandbox));
            Assert.AreEqual(CapabilityRule.Ask, cloud.Rules.RuleOf(CapabilityIds.Agent, LambdaTier.Production));
            Assert.AreEqual(CapabilityRule.Deny, cloud.Rules.RuleOf(CapabilityIds.Agent, LambdaTier.System));
            Assert.AreEqual(CapabilityRule.Deny, cloud.Rules.RuleOf(CapabilityIds.Agent, LambdaTier.Demo));

            // Operator override persists via REST API
            using var saved = await cloud.SendAsOperatorAsync(HttpMethod.Put, "/api/v1/admin/capabilities/agent",
                new AdminCapabilityRules(new() { ["Sandbox"] = "Allow" }));
            Assert.AreEqual(HttpStatusCode.OK, saved.StatusCode, await saved.Content.ReadAsStringAsync());
            Assert.AreEqual(CapabilityRule.Allow, cloud.Rules.RuleOf(CapabilityIds.Agent, LambdaTier.Sandbox));
        }

        // Community edition defaults: Sandbox=Ask, Production=Allow, System/Demo=Deny.
        var communityAgent = new FakeAgentProvider { SupportsTasks = true };
        var dataDir = Path.Combine(Path.GetTempPath(), "genhttp-lambda-tests", Guid.NewGuid().ToString("n"));

        string lambdaPrivate;

        await using (var community = await LambdaFixture.CreateCommunityAsync(
            o => LambdaFixture.WithPanel(o) with { DataDirectory = dataDir },
            agent: communityAgent))
        {
            Assert.IsTrue(CatalogOf(community).Installed.Any(c => c.Id == CapabilityIds.Agent));
            Assert.AreEqual(CapabilityRule.Ask, community.Rules.RuleOf(CapabilityIds.Agent, LambdaTier.Sandbox));
            Assert.AreEqual(CapabilityRule.Allow, community.Rules.RuleOf(CapabilityIds.Agent, LambdaTier.Production));
            Assert.AreEqual(CapabilityRule.Deny, community.Rules.RuleOf(CapabilityIds.Agent, LambdaTier.System));
            Assert.AreEqual(CapabilityRule.Deny, community.Rules.RuleOf(CapabilityIds.Agent, LambdaTier.Demo));

            var lambda = await community.CreateLambdaAsync("ask-agent");
            lambdaPrivate = lambda.PrivateKey;

            // Owner requests `agent` in Sandbox and operator approves it
            using var requested = await community.SendAsync(HttpMethod.Put, $"/api/v1/lambdas/{lambdaPrivate}/capabilities/agent/request",
                new CapabilityRequest("Summarize customer feedback"));
            Assert.AreEqual(HttpStatusCode.OK, requested.StatusCode, await requested.Content.ReadAsStringAsync());

            using var approved = await community.SendAsOperatorAsync(HttpMethod.Put, "/api/v1/admin/lambdas/ask-agent/capabilities/agent",
                new CapabilityDecision(true, "Approved for summaries"));
            Assert.AreEqual(HttpStatusCode.OK, approved.StatusCode, await approved.Content.ReadAsStringAsync());

            // Verify editor capability listing includes quota and disclosure
            using var capsResp = await community.GetAsync($"/api/v1/lambdas/{lambdaPrivate}/capabilities");
            Assert.AreEqual(HttpStatusCode.OK, capsResp.StatusCode);
            var capsJson = JsonNode.Parse(await capsResp.Content.ReadAsStringAsync())!.AsArray();
            var agentCap = capsJson.First(n => n!["id"]!.GetValue<string>() == CapabilityIds.Agent)!;
            Assert.AreEqual("Active", agentCap["state"]!.GetValue<string>());
            Assert.IsNotNull(agentCap["quota"], "quota populated for agent capability");
            Assert.IsNotNull(agentCap["disclosure"], "disclosure populated for agent capability");
            Assert.AreEqual("Test agent", agentCap["disclosure"]!["agent"]!.GetValue<string>());
            Assert.AreEqual("Only what a task carries.", agentCap["disclosure"]!["destinations"]![0]!["what"]!.GetValue<string>(),
                            "what a task sends, not what a build run does");
        }

        // Removing the agent integration later degrades gracefully through every door.
        SqliteConnection.ClearAllPools();

        await using (var withoutAgain = await LambdaFixture.CreateCommunityAsync(
            o => LambdaFixture.WithPanel(o) with { DataDirectory = dataDir },
            agent: null))
        {
            Assert.IsFalse(CatalogOf(withoutAgain).Installed.Any(c => c.Id == CapabilityIds.Agent));

            using var adminCaps = await withoutAgain.GetAsOperatorAsync("/api/v1/admin/capabilities");
            Assert.AreEqual(HttpStatusCode.OK, adminCaps.StatusCode);
            Assert.DoesNotContain("\"id\":\"agent\"", await adminCaps.Content.ReadAsStringAsync());

            using var ownerCaps = await withoutAgain.GetAsync($"/api/v1/lambdas/{lambdaPrivate}/capabilities");
            Assert.AreEqual(HttpStatusCode.OK, ownerCaps.StatusCode);
            Assert.DoesNotContain("\"id\":\"agent\"", await ownerCaps.Content.ReadAsStringAsync());
        }
    }

    /// <summary>
    /// Verifies compile-time gating (<c>LAMBDA0004</c> when withheld, zero extra
    /// <c>using</c> when granted), <c>CapabilityUse</c> detection, compilation of every
    /// C# snippet in <c>AgentCapability.Guide</c>, the 28 KB <c>platform_guide</c> budget
    /// with <c>agent</c> offered, and standalone export compilation + <c>LocalAgent</c> stub.
    /// </summary>
    [TestMethod]
    public async Task AgentCompileGateGuideExamplesAndStandaloneExportWorkEndToEnd()
    {
        var agent = new FakeAgentProvider();

        await using var fixture = await LambdaFixture.CreateCommunityAsync(LambdaFixture.WithPanel, agent: agent);

        var sandboxWithheld = fixture.Rules.SettingsFor(LambdaTier.Sandbox); // Ask -> not granted yet
        Assert.IsFalse(sandboxWithheld.Grants(CapabilityIds.Agent));

        // 1. Withheld: naming Agent, a contract type, or explicit using all fail with LAMBDA0004 + request hint
        var memberRef = await fixture.Deployments.ValidateAsync(
            LambdaFixture.Snippet("return Inline.Create().Get(async () => (await Agent.AskAsync(\"hi\")).Text);"),
            settings: sandboxWithheld);
        var memberDiag = memberRef.Diagnostics.FirstOrDefault(d => d.Id == "LAMBDA0004");
        Assert.IsNotNull(memberDiag, "Agent member withheld: " + FormatDiagnostics(memberRef));
        Assert.Contains("'agent'", memberDiag.Message);
        Assert.Contains("expected daily volume", memberDiag.Message, "includes request hint");

        var typeRef = await fixture.Deployments.ValidateAsync(
            LambdaFixture.Snippet("var r = new AgentRequest(\"hi\"); return Inline.Create().Get(() => r.Prompt);"),
            settings: sandboxWithheld);
        Assert.IsTrue(typeRef.Diagnostics.Any(d => d.Id == "LAMBDA0004" && d.Message.Contains("'agent'")),
            "bare AgentRequest type withheld: " + FormatDiagnostics(typeRef));

        var usingRef = await fixture.Deployments.ValidateAsync(
            LambdaFixture.Snippet("using GenHTTP.Lambda.Capabilities.Agent;\nreturn Inline.Create().Get(() => \"ok\");"),
            settings: sandboxWithheld);
        Assert.IsTrue(usingRef.Diagnostics.Any(d => d.Id == "LAMBDA0004" && d.Message.Contains("'agent'")),
            "explicit GenHTTP.Lambda.Capabilities.Agent namespace withheld: " + FormatDiagnostics(usingRef));

        // decided on what the name resolves to, however it is written
        foreach (var (code, how) in new[]
                 {
                     ("var r = new global::GenHTTP.Lambda.Capabilities.Agent.AgentRequest(\"hi\");\nreturn Inline.Create().Get(() => r.Prompt);", "named from the global namespace"),
                     ("var Agent = 0;\nvar r = new GenHTTP.Lambda.Capabilities.Agent.AgentRequest(\"hi\");\nreturn Inline.Create().Get(() => r.Prompt + Agent);", "named beside a variable of the lambda's own called Agent"),
                     ("using GenHTTP.Lambda.Capabilities;\nvar r = new Agent.AgentRequest(\"hi\");\nreturn Inline.Create().Get(() => r.Prompt);", "named from the namespace of the contracts")
                 })
        {
            var written = await fixture.Deployments.ValidateAsync(LambdaFixture.Snippet(code), settings: sandboxWithheld);

            Assert.IsTrue(written.Diagnostics.Any(d => d.Id == "LAMBDA0004" && d.Message.Contains("'agent'")), $"the agent's types {how}, withheld: " + FormatDiagnostics(written));
        }

        // 2. Granted (Production = Allow in Community): compiles with ZERO extra using directives
        var productionGranted = fixture.Rules.SettingsFor(LambdaTier.Production);
        Assert.IsTrue(productionGranted.Grants(CapabilityIds.Agent));

        // 3. Compile-verify EVERY C# code block in AgentCapability.Guide(...)
        var agentCap = CatalogOf(fixture).Find(CapabilityIds.Agent);
        Assert.IsNotNull(agentCap);

        var guideText = agentCap.Guide(new CapabilityGuideContext("https://example.test", "https://example.test"));
        var matches = CSharpFence.Matches(guideText);
        Assert.IsTrue(matches.Count >= 4, $"expected at least 4 C# examples in AgentCapability.Guide, found {matches.Count}");

        for (var i = 0; i < matches.Count; i++)
        {
            var snippet = matches[i].Groups[1].Value;
            var outcome = await fixture.Deployments.ValidateAsync(LambdaFixture.Snippet(snippet), settings: productionGranted);
            Assert.IsTrue(outcome.Success, $"AgentCapability.Guide example #{i + 1} failed to compile:\n{FormatDiagnostics(outcome)}\nCode:\n{snippet}");
        }

        // 4. platform_guide stays within the 28,000-byte budget even WITH `agent` installed and offered,
        //    and reflects the `agent` capability instead of claiming apps have no AI of their own.
        var guideService = fixture.Platform.Services.GetRequiredService<IGuideService>();
        var fullGuide = await guideService.WriteAsync("https://example.test");
        var guideBytes = Encoding.UTF8.GetByteCount(fullGuide);
        Assert.IsTrue(guideBytes <= 28_000, $"platform_guide exceeded 28,000 bytes with agent installed: {guideBytes} bytes");
        Assert.Contains("## agent", fullGuide);
        Assert.Contains("read_capability", fullGuide);
        Assert.DoesNotContain("Apps have no AI of their own", fullGuide);

        // 5. CapabilityUse detection + standalone export builds cleanly with LocalAgent stub
        await fixture.Rules.SaveAsync(CapabilityIds.Agent, new Dictionary<LambdaTier, CapabilityRule> { [LambdaTier.Sandbox] = CapabilityRule.Allow });

        var lambda = await fixture.CreateLambdaAsync("export-agent");
        await fixture.DeployAsync(lambda.PrivateKey, """
            return Inline.Create().Get(async () =>
            {
                var r = await Agent.AskAsync("hello");
                return new Reply(r.Succeeded, r.Status.ToString(), r.Text, r.Error);
            });

            public sealed record Reply(bool Succeeded, string Status, string? Text, string? Error);
            """);

        using (var capsResp = await fixture.GetAsync($"/api/v1/lambdas/{lambda.PrivateKey}/capabilities"))
        {
            var caps = JsonNode.Parse(await capsResp.Content.ReadAsStringAsync())!.AsArray();
            var entry = caps.First(n => n!["id"]!.GetValue<string>() == CapabilityIds.Agent)!;
            Assert.AreEqual(true, entry["uses"]!.GetValue<bool>(), "CapabilityUse detects Agent usage");
        }

        var exportDir = Path.Combine(Path.GetTempPath(), "genhttp-lambda-tests", $"agent-export-{Guid.NewGuid():n}");
        using (var zipResp = await fixture.GetAsync($"/api/v1/lambdas/{lambda.PrivateKey}/export"))
        {
            Assert.AreEqual(HttpStatusCode.OK, zipResp.StatusCode);
            using var archive = new ZipArchive(await zipResp.Content.ReadAsStreamAsync());
            var names = archive.Entries.Select(e => e.FullName).ToList();

            Assert.IsTrue(names.Any(n => n.EndsWith("/Platform/Capabilities/LocalAgent.cs", StringComparison.Ordinal)),
                "export includes LocalAgent.cs: " + string.Join(", ", names));
            Assert.IsTrue(names.Any(n => n.EndsWith("/Platform/Contracts/ILambdaAgent.cs", StringComparison.Ordinal)),
                "export includes ILambdaAgent contract");

            archive.ExtractToDirectory(exportDir);
        }

        var usings = await File.ReadAllTextAsync(Path.Combine(exportDir, lambda.PublicKey, "Platform", "Usings.cs"));
        Assert.Contains("global using GenHTTP.Lambda.Capabilities.Agent;", usings);

        var localStub = await File.ReadAllTextAsync(Path.Combine(exportDir, lambda.PublicKey, "Platform", "Capabilities", "LocalAgent.cs"));
        Assert.Contains("AgentResultStatus.Unavailable", localStub);

        var (_, exit, output) = await ProjectBuild.RunAsync(lambda.PublicKey, Path.Combine(exportDir, lambda.PublicKey));
        Assert.AreEqual(0, exit, "exported project with Agent capability builds cleanly:\n" + output);
        Assert.IsEmpty(ProjectBuild.Warnings(output), "and without a warning of the compiler's - LocalAgent.cs and the contracts are the platform's:\n" + string.Join("\n", ProjectBuild.Warnings(output)));
    }

    /// <summary>
    /// Verifies end-to-end execution through a real deployed lambda: simple text,
    /// typed <c>&lt;T&gt;</c> schema generation + case-insensitive deserialization + invalid
    /// schema failure, input attachments, output files, mixed elements, progress
    /// callbacks, timeout capping, validation errors, all <c>AgentResultStatus</c>
    /// outcomes, runtime fail-closed on revocation/block, <c>ISeverable</c>, and
    /// real loopback HTTP streaming through <c>ClaudeCodeAgent</c> + <c>FakeAgent</c>.
    /// </summary>
    [TestMethod]
    public async Task AgentExecutionSupportsTextTypedAttachmentsProgressAllOutcomesAndFailClosed()
    {
        var agent = new FakeAgentProvider();

        await using var fixture = await LambdaFixture.CreateWithAgentAsync(agent, LambdaFixture.WithPanel);

        await fixture.Rules.SaveAsync(CapabilityIds.Agent, new Dictionary<LambdaTier, CapabilityRule> { [LambdaTier.Sandbox] = CapabilityRule.Allow });

        // Configure operator task limits (max timeout 45s, max turns 7) and options
        using (var cfgResp = await fixture.SendAsOperatorAsync(HttpMethod.Put, "/api/v1/admin/agent",
            new AgentSettingsRequest(
                TaskOptions: new Dictionary<string, string?> { ["engine"] = "thorough" },
                TaskLimits: new AgentLimitsModel(45, 7))))
        {
            Assert.AreEqual(HttpStatusCode.OK, cfgResp.StatusCode, await cfgResp.Content.ReadAsStringAsync());
        }

        var lambda = await fixture.CreateLambdaAsync("ai-runner");

        await fixture.DeployAsync(lambda.PrivateKey, """
            var holder = new AgentHolder(Agent);

            return Inline.Create()
                .Get("text", async () =>
                {
                    var r = await Agent.AskAsync("User prompt here", "App system prompt");
                    return new SimpleReply(r.Succeeded, r.Status.ToString(), r.Text, r.Error);
                })
                .Get("typed", async () =>
                {
                    var r = await Agent.AskAsync<Review>("Analyze this", "Return structured Review");
                    return new TypedReply(r.Succeeded, r.Status.ToString(), r.Value, r.Text, r.Error);
                })
                .Get("mixed", async () =>
                {
                    var states = new List<string>();
                    var progress = new Progress<AgentProgress>(p => states.Add($"{p.State}:{p.QueuePosition}"));
                    var req = new AgentRequest(
                        Prompt: "Process csv",
                        SystemPrompt: "Produce report",
                        Attachments: [new AgentInputFile("data.csv", "text/csv", Encoding.UTF8.GetBytes("a,b\n1,2"))],
                        Timeout: TimeSpan.FromSeconds(300) // exceeds 45s cap -> should be capped
                    );
                    var r = await Agent.RunAsync(req, progress);
                    await Task.Delay(25);
                    return new MixedReply(
                        r.Succeeded,
                        r.Status.ToString(),
                        r.Text,
                        r.Read<Review>(),
                        r.Files.Select(f => new FileOut(f.Name, f.MediaType, Encoding.UTF8.GetString(f.Content.Span), f.Description)).ToArray(),
                        states.ToArray()
                    );
                })
                .Get("invalid", async () =>
                {
                    var r = await Agent.AskAsync("   ");
                    return new SimpleReply(r.Succeeded, r.Status.ToString(), r.Text, r.Error);
                })
                .Get("cached", async () =>
                {
                    var r = await holder.Agent.AskAsync("via cached reference");
                    return new SimpleReply(r.Succeeded, r.Status.ToString(), r.Text, r.Error);
                });

            public sealed record Review(string Title, int Score);
            public sealed record SimpleReply(bool Succeeded, string Status, string? Text, string? Error);
            public sealed record TypedReply(bool Succeeded, string Status, Review? Value, string? Text, string? Error);
            public sealed record FileOut(string Name, string MediaType, string Text, string? Description);
            public sealed record MixedReply(bool Succeeded, string Status, string? Text, Review? Obj, FileOut[] Files, string[] States);
            public sealed class AgentHolder(ILambdaAgent agent) { public ILambdaAgent Agent { get; } = agent; }
            """);

        // 1. Simple text call: verify prompt / systemPrompt separation + operator options/limits forwarded
        using (var textResp = await fixture.GetAsync("/text", host: "ai-runner.localhost"))
        {
            Assert.AreEqual(HttpStatusCode.OK, textResp.StatusCode);
            var body = JsonNode.Parse(await textResp.Content.ReadAsStringAsync())!;
            Assert.AreEqual(true, body["succeeded"]!.GetValue<bool>());
            Assert.AreEqual("Completed", body["status"]!.GetValue<string>());
            Assert.AreEqual("echo: User prompt here", body["text"]!.GetValue<string>());
        }

        var firstReq = agent.ReceivedTasks.Last();
        Assert.AreEqual("User prompt here", firstReq.Prompt);
        Assert.AreEqual("App system prompt", firstReq.SystemPrompt);
        Assert.AreEqual("thorough", firstReq.Options["engine"]);
        Assert.AreEqual(TimeSpan.FromSeconds(45), firstReq.Limits.Time);
        Assert.AreEqual(7, firstReq.Limits.Steps);

        // 2. Typed <T> structured output: case-insensitive deserialization + schema generation
        agent.TaskHandler = (req, _) => StreamEvents(
            new AgentTaskStarted(DateTimeOffset.UtcNow),
            new AgentTaskCompleted(DateTimeOffset.UtcNow, AgentTaskOutcome.Completed,
            [
                new AgentTaskObject("""{"title":"Great","score":9}"""),
                new AgentTaskText("Done analyzing.")
            ]));

        using (var typedResp = await fixture.GetAsync("/typed", host: "ai-runner.localhost"))
        {
            var body = JsonNode.Parse(await typedResp.Content.ReadAsStringAsync())!;
            Assert.AreEqual(true, body["succeeded"]!.GetValue<bool>());
            Assert.AreEqual("Great", body["value"]!["title"]!.GetValue<string>());
            Assert.AreEqual(9, body["value"]!["score"]!.GetValue<int>());
            Assert.AreEqual("Done analyzing.", body["text"]!.GetValue<string>());
        }

        var typedReq = agent.ReceivedTasks.Last();
        Assert.IsNotNull(typedReq.OutputSchema, "JSON schema generated for plain C# record");
        Assert.Contains("\"title\"", typedReq.OutputSchema);
        Assert.Contains("\"score\"", typedReq.OutputSchema);
        Assert.Contains("\"integer\"", typedReq.OutputSchema);

        // 3. Invalid structured output for <T> -> Failed with Value == null
        agent.TaskHandler = (_, _) => StreamEvents(
            new AgentTaskStarted(DateTimeOffset.UtcNow),
            new AgentTaskCompleted(DateTimeOffset.UtcNow, AgentTaskOutcome.Completed,
            [
                new AgentTaskObject("""{"wrongField":true}""")
            ]));

        using (var badTypedResp = await fixture.GetAsync("/typed", host: "ai-runner.localhost"))
        {
            var body = JsonNode.Parse(await badTypedResp.Content.ReadAsStringAsync())!;
            Assert.AreEqual(false, body["succeeded"]!.GetValue<bool>());
            Assert.AreEqual("Failed", body["status"]!.GetValue<string>());
            Assert.IsNull(body["value"]);
        }

        // 4. Mixed elements + attachments + progress callbacks + timeout capping
        agent.TaskHandler = (_, _) => StreamEvents(
            new AgentTaskQueued(DateTimeOffset.UtcNow, 2),
            new AgentTaskStarted(DateTimeOffset.UtcNow),
            new AgentTaskWaiting(DateTimeOffset.UtcNow, AgentWaitReason.RateLimited, null, "Waiting for rate limit"),
            new AgentTaskStarted(DateTimeOffset.UtcNow),
            new AgentTaskCompleted(DateTimeOffset.UtcNow, AgentTaskOutcome.Completed,
            [
                new AgentTaskObject("""{"title":"Report","score":10}""", "summary"),
                new AgentTaskFile("report.csv", "text/csv", Encoding.UTF8.GetBytes("x,y\n3,4"), "Cleaned CSV"),
                new AgentTaskText("Summary ready.")
            ]));

        using (var mixedResp = await fixture.GetAsync("/mixed", host: "ai-runner.localhost"))
        {
            var body = JsonNode.Parse(await mixedResp.Content.ReadAsStringAsync())!;
            Assert.AreEqual(true, body["succeeded"]!.GetValue<bool>());
            Assert.AreEqual("Summary ready.", body["text"]!.GetValue<string>());
            Assert.AreEqual("Report", body["obj"]!["title"]!.GetValue<string>());
            Assert.AreEqual("report.csv", body["files"]![0]!["name"]!.GetValue<string>());
            Assert.AreEqual("x,y\n3,4", body["files"]![0]!["text"]!.GetValue<string>());

            var states = body["states"]!.AsArray().Select(s => s!.GetValue<string>()).ToList();
            Assert.Contains("Queued:2", states);
            Assert.Contains("Running:", states);
            Assert.Contains("Waiting:", states);
        }

        var mixedReq = agent.ReceivedTasks.Last();
        Assert.AreEqual(1, mixedReq.Attachments.Count);
        Assert.AreEqual("data.csv", mixedReq.Attachments[0].Name);
        Assert.AreEqual(TimeSpan.FromSeconds(45), mixedReq.Limits.Time, "requested 300s timeout capped to operator 45s max");

        // 5. Validation error returns Failed cleanly without invoking provider
        var countBeforeInvalid = agent.ReceivedTasks.Count;
        using (var invalidResp = await fixture.GetAsync("/invalid", host: "ai-runner.localhost"))
        {
            var body = JsonNode.Parse(await invalidResp.Content.ReadAsStringAsync())!;
            Assert.AreEqual(false, body["succeeded"]!.GetValue<bool>());
            Assert.AreEqual("Failed", body["status"]!.GetValue<string>());
            Assert.IsFalse(string.IsNullOrWhiteSpace(body["error"]?.GetValue<string>()));
        }
        Assert.AreEqual(countBeforeInvalid, agent.ReceivedTasks.Count, "invalid input rejected before provider dispatch");

        // 6. All AgentResultStatus outcomes mapped cleanly
        var statusCases = new (AgentTaskOutcome Outcome, string ExpectedStatus)[]
        {
            (AgentTaskOutcome.Declined, "Declined"),
            (AgentTaskOutcome.TimedOut, "TimedOut"),
            (AgentTaskOutcome.OutOfSteps, "TimedOut"),
            (AgentTaskOutcome.Busy, "Busy"),
            (AgentTaskOutcome.Unavailable, "Unavailable"),
            (AgentTaskOutcome.SignInFailed, "Unavailable"),
            (AgentTaskOutcome.Cancelled, "Cancelled"),
            (AgentTaskOutcome.Failed, "Failed")
        };

        foreach (var (outcome, expectedStatus) in statusCases)
        {
            agent.TaskHandler = (_, _) => StreamEvents(
                new AgentTaskStarted(DateTimeOffset.UtcNow),
                new AgentTaskCompleted(DateTimeOffset.UtcNow, outcome, [], $"detail-{outcome}"));

            using var r = await fixture.GetAsync("/text", host: "ai-runner.localhost");
            var body = JsonNode.Parse(await r.Content.ReadAsStringAsync())!;
            Assert.AreEqual(false, body["succeeded"]!.GetValue<bool>(), $"outcome {outcome}");
            Assert.AreEqual(expectedStatus, body["status"]!.GetValue<string>(), $"outcome {outcome}");
        }

        // 7. Runtime fail-closed on grant revocation + ISeverable on platform disposal
        var lambdaId = (await fixture.Lambdas.GetIdAsync(lambda.PrivateKey))!.Value;
        var binding = (ILambdaAgent)CatalogOf(fixture).Find(CapabilityIds.Agent)!.Bind(new DataScope(lambdaId))!;
        Assert.IsInstanceOfType<ISeverable>(binding, "binding implements ISeverable");

        await fixture.Rules.SaveAsync(CapabilityIds.Agent, new Dictionary<LambdaTier, CapabilityRule> { [LambdaTier.Sandbox] = CapabilityRule.Deny });

        var afterRevoke = await binding.AskAsync("still cached");
        Assert.AreEqual(AgentResultStatus.Unavailable, afterRevoke.Status, "revoked grant fails closed to Unavailable");

        // Re-grant then block lambda -> also fails closed to Unavailable
        await fixture.Rules.SaveAsync(CapabilityIds.Agent, new Dictionary<LambdaTier, CapabilityRule> { [LambdaTier.Sandbox] = CapabilityRule.Allow });
        await fixture.Blocking.BlockAsync(lambda.PrivateKey, "Policy violation", []);

        var afterBlock = await binding.AskAsync("blocked lambda");
        Assert.AreEqual(AgentResultStatus.Unavailable, afterBlock.Status, "blocked lambda fails closed to Unavailable");

        // Severing releases platform reference and returns Unavailable
        ((ISeverable)binding).Sever();
        var afterSever = await binding.AskAsync("after sever");
        Assert.AreEqual(AgentResultStatus.Unavailable, afterSever.Status, "severed binding fails closed to Unavailable");

        // 8. Real loopback HTTP streaming through ClaudeCodeAgent + FakeAgent
        await using var fakeRunner = FakeAgent.Start();
        fakeRunner.Streams = true;

        await using var runnerFixture = await LambdaFixture.CreateAsync(o => LambdaFixture.WithPanel(o) with
        {
            AgentUrl = fakeRunner.Url,
            AgentToken = "runner-secret-token"
        });

        await runnerFixture.Rules.SaveAsync(CapabilityIds.Agent, new Dictionary<LambdaTier, CapabilityRule> { [LambdaTier.Sandbox] = CapabilityRule.Allow });
        var httpLambda = await runnerFixture.CreateLambdaAsync("http-ai");
        await runnerFixture.DeployAsync(httpLambda.PrivateKey, """
            return Inline.Create().Get(async () =>
            {
                var r = await Agent.AskAsync("ping runner");
                return new Reply(r.Succeeded, r.Status.ToString(), r.Text);
            });

            public sealed record Reply(bool Succeeded, string Status, string? Text);
            """);

        using (var httpResp = await runnerFixture.GetAsync("/", host: "http-ai.localhost"))
        {
            Assert.AreEqual(HttpStatusCode.OK, httpResp.StatusCode);
            var body = JsonNode.Parse(await httpResp.Content.ReadAsStringAsync())!;
            Assert.AreEqual(true, body["succeeded"]!.GetValue<bool>());
            Assert.AreEqual("runner: ping runner", body["text"]!.GetValue<string>());
        }

        Assert.AreEqual(1, fakeRunner.ReceivedTasks.Count, "ClaudeCodeAgent dispatched POST /task over HTTP");

        // 503 from runner maps to Busy
        fakeRunner.RefuseTask = HttpStatusCode.ServiceUnavailable;
        using (var busyResp = await runnerFixture.GetAsync("/", host: "http-ai.localhost"))
        {
            var body = JsonNode.Parse(await busyResp.Content.ReadAsStringAsync())!;
            Assert.AreEqual("Busy", body["status"]!.GetValue<string>());
        }
    }

    /// <summary>
    /// Verifies DB-persisted daily quotas, per-tier limits, per-lambda overrides,
    /// preview sharing, spend/refund rules (queued cancel &amp; Busy/Unavailable refund;
    /// started cancel &amp; Completed/Declined/TimedOut/Failed keep spent), per-lambda
    /// concurrency cap, aggregate operator usage &amp; telemetry, and strict privacy
    /// (zero end-user content in logs or <c>agent_runs</c>).
    /// </summary>
    [TestMethod]
    public async Task AgentQuotasConcurrencyOverridesPreviewsTelemetryAndPrivacyAreEnforced()
    {
        var agent = new FakeAgentProvider();

        await using var collector = FakeCollector.Start();
        await using var fixture = await LambdaFixture.CreateWithAgentAsync(agent,
            o => LambdaFixture.WithPanel(o) with { UsageReportUrl = collector.Url });

        await fixture.Rules.SaveAsync(CapabilityIds.Agent, new Dictionary<LambdaTier, CapabilityRule> { [LambdaTier.Sandbox] = CapabilityRule.Allow });

        // Set Sandbox tier daily limit to 2 via PUT /admin/limits
        var currentLimits = fixture.Limits.Get();
        var updatedLimits = new LimitsModel(
            currentLimits.DefaultTier.ToString(),
            new TierLimitsModel(currentLimits.Sandbox.BuildBytes, currentLimits.Sandbox.DataBytes, currentLimits.Sandbox.AnalyticsDays, currentLimits.Sandbox.Label, 2),
            new TierLimitsModel(currentLimits.Production.BuildBytes, currentLimits.Production.DataBytes, currentLimits.Production.AnalyticsDays, currentLimits.Production.Label, 10),
            new TierLimitsModel(currentLimits.System.BuildBytes, currentLimits.System.DataBytes, currentLimits.System.AnalyticsDays, currentLimits.System.Label, null),
            currentLimits.Versions,
            currentLimits.Features,
            (int)currentLimits.OfflineAfter.TotalHours,
            (int)currentLimits.RemovedAfter.TotalHours,
            currentLimits.ShowcaseImageBytes,
            currentLimits.RequestsPerSecond,
            currentLimits.BuildsPerDay);

        using (var limResp = await fixture.SendAsOperatorAsync(HttpMethod.Put, "/api/v1/admin/limits", updatedLimits))
        {
            Assert.AreEqual(HttpStatusCode.OK, limResp.StatusCode, await limResp.Content.ReadAsStringAsync());
        }

        Assert.AreEqual(2, fixture.Limits.PolicyOf(LambdaTier.Sandbox).AgentQueriesPerDay);

        var lambda = await fixture.CreateLambdaAsync("quota-app");
        var lambdaId = (await fixture.Lambdas.GetIdAsync(lambda.PrivateKey))!.Value;

        const string secretUserText = "PRIVATE_USER_DATA_SHOULD_NEVER_BE_LOGGED_12345";
        const string secretSystemText = "PRIVATE_SYSTEM_PROMPT_SHOULD_NEVER_BE_LOGGED_67890";
        const string secretReplyText = "PRIVATE_MODEL_OUTPUT_SHOULD_NEVER_BE_LOGGED_54321";

        agent.TaskHandler = (_, _) => StreamEvents(
            new AgentTaskStarted(DateTimeOffset.UtcNow),
            new AgentTaskCompleted(DateTimeOffset.UtcNow, AgentTaskOutcome.Completed, [new AgentTaskText(secretReplyText)]));

        await fixture.DeployAsync(lambda.PrivateKey, $$"""
            return Inline.Create().Get(async () =>
            {
                var r = await Agent.AskAsync("{{secretUserText}}", "{{secretSystemText}}");
                return new Reply(r.Succeeded, r.Status.ToString(), r.Text);
            });

            public sealed record Reply(bool Succeeded, string Status, string? Text);
            """);

        // 1. Spend 1 query via live lambda -> succeeds (used = 1/2)
        using (var first = await fixture.GetAsync("/", host: "quota-app.localhost"))
        {
            var body = JsonNode.Parse(await first.Content.ReadAsStringAsync())!;
            Assert.AreEqual("Completed", body["status"]!.GetValue<string>());
            Assert.AreEqual(secretReplyText, body["text"]!.GetValue<string>());
        }

        // 2. Spend/refund rules: Busy & Unavailable refund quota
        var binding = (ILambdaAgent)CatalogOf(fixture).Find(CapabilityIds.Agent)!.Bind(new DataScope(lambdaId))!;

        agent.TaskHandler = (_, _) => StreamEvents(
            new AgentTaskCompleted(DateTimeOffset.UtcNow, AgentTaskOutcome.Busy, [], "Busy"));
        Assert.AreEqual(AgentResultStatus.Busy, (await binding.AskAsync("busy call")).Status);

        agent.TaskHandler = (_, _) => StreamEvents(
            new AgentTaskCompleted(DateTimeOffset.UtcNow, AgentTaskOutcome.Unavailable, [], "Down"));
        Assert.AreEqual(AgentResultStatus.Unavailable, (await binding.AskAsync("down call")).Status);

        // Queued cancellation refunds quota
        var queuedEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        agent.TaskHandler = (req, ct) => WaitUntilCancelledAsync(queuedEntered, started: false, ct);

        using (var cancelQueued = new CancellationTokenSource())
        {
            var call = binding.AskAsync("cancel queued", cancellation: cancelQueued.Token).AsTask();
            await queuedEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            cancelQueued.Cancel();
            var res = await call;
            Assert.AreEqual(AgentResultStatus.Cancelled, res.Status);
        }

        // Quota must STILL be 1/2 after Busy, Unavailable, and queued cancellation!
        var quotaAfterRefunds = await ReadQuotaAsync(fixture, lambda.PrivateKey);
        Assert.AreEqual(1, quotaAfterRefunds.Used, "Busy, Unavailable, and queued cancel refund quota");
        Assert.AreEqual(2, quotaAfterRefunds.Limit);

        // 3. Cancellation AFTER execution started keeps quota spent (used = 2/2)
        var startedEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        agent.TaskHandler = (req, ct) => WaitUntilCancelledAsync(startedEntered, started: true, ct);

        using (var cancelRunning = new CancellationTokenSource())
        {
            var call = binding.AskAsync("cancel running", cancellation: cancelRunning.Token).AsTask();
            await startedEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            cancelRunning.Cancel();
            var res = await call;
            Assert.AreEqual(AgentResultStatus.Cancelled, res.Status);
        }

        var quotaAfterStartedCancel = await ReadQuotaAsync(fixture, lambda.PrivateKey);
        Assert.AreEqual(2, quotaAfterStartedCancel.Used, "cancellation after execution started keeps quota spent");

        // 4. Quota now exhausted (2/2) -> next call returns QuotaExceeded
        agent.TaskHandler = (_, _) => StreamEvents(
            new AgentTaskStarted(DateTimeOffset.UtcNow),
            new AgentTaskCompleted(DateTimeOffset.UtcNow, AgentTaskOutcome.Completed, [new AgentTaskText("ok")]));

        Assert.AreEqual(AgentResultStatus.QuotaExceeded, (await binding.AskAsync("over limit")).Status);

        // 5. Per-lambda override via PUT /admin/lambdas/{publicKey}/agent-limit raises allowance to 5
        using (var overrideResp = await fixture.SendAsOperatorAsync(HttpMethod.Put, "/api/v1/admin/lambdas/quota-app/agent-limit",
            new AgentLimitRequest(5)))
        {
            Assert.AreEqual(HttpStatusCode.OK, overrideResp.StatusCode, await overrideResp.Content.ReadAsStringAsync());
            var detail = JsonNode.Parse(await overrideResp.Content.ReadAsStringAsync())!;
            Assert.AreEqual(5, detail["lambda"]!["agentQueriesPerDay"]!.GetValue<int>());
        }

        var quotaAfterOverride = await ReadQuotaAsync(fixture, lambda.PrivateKey);
        Assert.AreEqual(5, quotaAfterOverride.Limit);
        Assert.AreEqual(true, quotaAfterOverride.Own);

        // 6. Feature preview shares parent lambda's grant, daily quota, and concurrency cap
        using var createFeature = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{lambda.PrivateKey}/features",
            new CreateFeatureRequest("try-ai"));
        Assert.AreEqual(HttpStatusCode.Created, createFeature.StatusCode, await createFeature.Content.ReadAsStringAsync());
        var featureKey = JsonNode.Parse(await createFeature.Content.ReadAsStringAsync())!["key"]!.GetValue<string>();

        using (var startPreview = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{lambda.PrivateKey}/features/{featureKey}/preview/start"))
        {
            Assert.AreEqual(HttpStatusCode.OK, startPreview.StatusCode, await startPreview.Content.ReadAsStringAsync());
        }

        using (var previewCall = await fixture.GetAsync($"/features/{featureKey}/"))
        {
            Assert.AreEqual(HttpStatusCode.OK, previewCall.StatusCode, await previewCall.Content.ReadAsStringAsync());
            var body = JsonNode.Parse(await previewCall.Content.ReadAsStringAsync())!;
            Assert.AreEqual("Completed", body["status"]!.GetValue<string>(), "feature preview shares parent lambda grant");
        }

        Assert.AreEqual(3, (await ReadQuotaAsync(fixture, lambda.PrivateKey)).Used, "preview execution increments parent lambda daily quota");

        // 7. Per-lambda concurrency cap (default 1): overlapping call returns Busy fast without spending quota
        var holdEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var holdRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        agent.TaskHandler = (_, ct) => HoldUntilReleasedAsync(holdEntered, holdRelease.Task, ct);

        var inFlight = binding.AskAsync("first concurrent").AsTask();
        await holdEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var secondConcurrent = await binding.AskAsync("second concurrent");
        Assert.AreEqual(AgentResultStatus.Busy, secondConcurrent.Status, "second concurrent task for same lambda returns Busy");

        holdRelease.SetResult();
        var firstFinished = await inFlight;
        Assert.AreEqual(AgentResultStatus.Completed, firstFinished.Status);
        Assert.AreEqual(4, (await ReadQuotaAsync(fixture, lambda.PrivateKey)).Used, "Busy concurrency rejection did not consume quota");

        // Clearing per-lambda override restores tier limit (2)
        using (var clearResp = await fixture.SendAsOperatorAsync(HttpMethod.Put, "/api/v1/admin/lambdas/quota-app/agent-limit",
            new AgentLimitRequest(null)))
        {
            Assert.AreEqual(HttpStatusCode.OK, clearResp.StatusCode);
        }
        Assert.AreEqual(2, (await ReadQuotaAsync(fixture, lambda.PrivateKey)).Limit);

        // 8. Operator aggregate usage & UsageSurvey telemetry (aggregate counts only, no lambda names/prompts)
        using (var usageResp = await fixture.GetAsOperatorAsync("/api/v1/admin/agent/usage?days=30"))
        {
            Assert.AreEqual(HttpStatusCode.OK, usageResp.StatusCode);
            var raw = await usageResp.Content.ReadAsStringAsync();
            var usage = JsonNode.Parse(raw)!;
            Assert.IsNotNull(usage["tasks"]);
            Assert.AreEqual(4, usage["tasks"]!["queries"]!.GetValue<int>());
            Assert.AreEqual(3, usage["tasks"]!["completed"]!.GetValue<int>());
            Assert.AreEqual(1, usage["tasks"]!["failed"]!.GetValue<int>());
            Assert.AreEqual(1, usage["tasks"]!["lambdas"]!.GetValue<int>());
            Assert.DoesNotContain("quota-app", raw);
            Assert.DoesNotContain(secretUserText, raw);
        }

        await fixture.Platform.Services.GetRequiredService<IUsageReportService>().SendAsync();
        var telemetryBody = collector.Reports.Last().Body;
        var telemetry = JsonNode.Parse(telemetryBody)!;
        Assert.IsNotNull(telemetry["capabilities"]!["agent"], "usage report includes capabilities.agent");
        Assert.AreEqual(4, telemetry["activity"]!["agentTasks"]!["queries"]!.GetValue<int>());
        Assert.AreEqual(1, telemetry["activity"]!["agentTasks"]!["lambdas"]!.GetValue<int>());
        Assert.DoesNotContain("quota-app", telemetryBody);
        Assert.DoesNotContain(secretUserText, telemetryBody);

        // 9. Strict privacy invariant: ZERO end-user content in server logs and ZERO rows in agent_runs
        var logLines = await fixture.LogAsync();
        var allLogs = string.Join("\n", logLines.Select(l => $"{l.Text} {l.Detail}"));
        Assert.DoesNotContain(secretUserText, allLogs, "logs must never contain task prompts");
        Assert.DoesNotContain(secretSystemText, allLogs, "logs must never contain task system prompts");
        Assert.DoesNotContain(secretReplyText, allLogs, "logs must never contain task outputs");

        var dbFactory = fixture.Platform.Services.GetRequiredService<IDbContextFactory<LambdaDbContext>>();
        await using var db = await dbFactory.CreateDbContextAsync();
        Assert.AreEqual(0, await db.AgentRuns.CountAsync(), "app tasks are never stored in agent_runs");
    }

    #region Helpers

    private static ICapabilityCatalog CatalogOf(LambdaFixture fixture)
        => fixture.Platform.Services.GetRequiredService<ICapabilityCatalog>();

    private static string FormatDiagnostics(CompilationOutcome outcome)
        => string.Join("; ", outcome.Diagnostics.Select(d => $"{d.Id} {d.File}:{d.Line} {d.Message}"));

    private static async ValueTask<(int Used, int? Limit, bool Own)> ReadQuotaAsync(LambdaFixture fixture, string privateKey)
    {
        using var resp = await fixture.GetAsync($"/api/v1/lambdas/{privateKey}/capabilities");
        var caps = JsonNode.Parse(await resp.Content.ReadAsStringAsync())!.AsArray();
        var quota = caps.First(n => n!["id"]!.GetValue<string>() == CapabilityIds.Agent)!["quota"]!;
        return (
            quota["used"]!.GetValue<int>(),
            quota["limit"]?.GetValue<int>(),
            quota["own"]!.GetValue<bool>()
        );
    }

    private static async IAsyncEnumerable<AgentTaskEvent> StreamEvents(params AgentTaskEvent[] events)
    {
        foreach (var ev in events)
        {
            await Task.Yield();
            yield return ev;
        }
    }

    private static async IAsyncEnumerable<AgentTaskEvent> WaitUntilCancelledAsync(
        TaskCompletionSource entered,
        bool started,
        [EnumeratorCancellation] CancellationToken cancellation)
    {
        yield return new AgentTaskQueued(DateTimeOffset.UtcNow, 1);

        if (started)
        {
            yield return new AgentTaskStarted(DateTimeOffset.UtcNow);
        }

        entered.TrySetResult();

        await Task.Delay(Timeout.InfiniteTimeSpan, cancellation);
    }

    private static async IAsyncEnumerable<AgentTaskEvent> HoldUntilReleasedAsync(
        TaskCompletionSource entered,
        Task release,
        [EnumeratorCancellation] CancellationToken cancellation)
    {
        yield return new AgentTaskStarted(DateTimeOffset.UtcNow);
        entered.TrySetResult();
        await release.WaitAsync(cancellation);
        yield return new AgentTaskCompleted(DateTimeOffset.UtcNow, AgentTaskOutcome.Completed, [new AgentTaskText("released")]);
    }

    #endregion

}
