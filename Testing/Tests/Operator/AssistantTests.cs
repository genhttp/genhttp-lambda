using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using GenHTTP.Lambda.Api.Agents;
using GenHTTP.Lambda.Configuration;
using GenHTTP.Lambda.Rest.Model;
using GenHTTP.Lambda.Services.Agents;
using GenHTTP.Lambda.Tests.Infrastructure;

using GenHTTP.Testing;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Tests.Operator;

/// <summary>
/// The assistant of the administration panel: an operator writes to the
/// installation's agent, which works for them with the operator's tools and
/// those of the lambdas - for exactly as long as its run is on.
/// </summary>
[TestClass]
public sealed class AssistantTests
{

    #region Working

    /// <summary>
    /// An operator has a broken lambda fixed: with nothing switched on for it, at both endpoints, on the record - and with every door shut the moment it is over.
    /// </summary>
    [TestMethod]
    public async Task TheAssistantWorksWithBothEndpointsForAsLongAsItsRunIsOn()
    {
        var agent = new FakeAgentProvider { Capabilities = FakeAgentProvider.Operating };

        await using var fixture = await LambdaFixture.CreateCommunityAsync(LambdaFixture.WithPanel, agent: agent);

        await ItIsThereWhateverTheAgentDoesForOthersAsync(fixture);
        await ItFixesALambdaAndEveryStepSaysWhichAsync(fixture, agent);
        await WhatOnlyTheOwnerDoesIsRefusedItTooAsync(fixture, agent);
        await NoKeyIsInWhatItSaysAsync(fixture, agent);
        await StoppedItReachesNothingEvenWhereTheAgentIsDeafAsync(fixture, agent);
        await NobodyElsesRunGetsToTheOperatorsToolsAsync(fixture, agent);
    }

    private static async Task ItIsThereWhateverTheAgentDoesForOthersAsync(LambdaFixture fixture)
    {
        var settings = await fixture.OperateAsync<JsonObject>(HttpMethod.Put, "agent", new { builds = false, changes = false });

        Assert.IsTrue(settings["assistant"]!.GetValue<bool>(), "nothing has to be switched on, and switching the others off does not switch it off");

        Assert.IsTrue((await fixture.OperateAsync<AdminOverviewResponse>(HttpMethod.Get, "overview")).Assistant, "the panel has a section for it");

        var offer = await fixture.OperateAsync<AssistantOffer>(HttpMethod.Get, "assistant");

        Assert.IsTrue(offer.Asks && offer.ReturnsFiles);
        Assert.IsNotNull(offer.Attachments, "the files the agent takes");

        foreach (var (token, status) in new[] { (null, HttpStatusCode.Unauthorized), ("wrong", HttpStatusCode.Forbidden) })
        {
            using var refused = await fixture.OperateAsync(HttpMethod.Get, "assistant/conversations", token: token);

            Assert.AreEqual(status, refused.StatusCode, "a conversation is the operator's");
        }
    }

    private static async Task ItFixesALambdaAndEveryStepSaysWhichAsync(LambdaFixture fixture, FakeAgentProvider agent)
    {
        var broken = await fixture.CreateLambdaAsync("broken");
        var fine = await fixture.CreateLambdaAsync("fine");

        await fixture.DeployAsync(broken.PrivateKey, "return Content.From(Resource.FromString(\"before\"));");

        var started = await AskAsync(fixture, null, "Fix the lambda that is broken");

        var run = agent.Last;

        // what it is handed: both endpoints, a credential, and nothing that outlives the run
        Assert.AreEqual(AgentTask.Operate, run.Handed.Task);
        Assert.IsNull(run.Handed.Lambda, "it works on no lambda in particular");
        Assert.IsTrue(run.Handed.Access.Operator!.EndsWith("/admin/mcp", StringComparison.Ordinal), run.Handed.Access.Operator);
        Assert.DoesNotContain(LambdaFixture.OperatorToken, JsonSerializer.Serialize(run.Handed), "the admin token is never handed to an agent");

        run.Start();

        // the operator's tools
        await ToolAsync(fixture, "/admin/mcp", "read_lambda", new JsonObject { ["publicKey"] = "broken" }, run.Credential);
        await ToolAsync(fixture, "/admin/mcp", "change_tier", new JsonObject { ["publicKey"] = "fine", ["tier"] = "Production" }, run.Credential);

        var nothing = await ToolAsync(fixture, "/admin/mcp", "read_lambda", new JsonObject { ["publicKey"] = "not-there" }, run.Credential, refused: true);

        Assert.Contains("not-there", nothing.ToJsonString());

        // and those of the lambda, once it asked for the key
        var key = (await ToolAsync(fixture, "/admin/mcp", "read_editor_key", new JsonObject { ["publicKey"] = "broken" }, run.Credential))["privateKey"]!.GetValue<string>();

        Assert.AreEqual(broken.PrivateKey, key);

        var feature = (await ToolAsync(fixture, "/mcp", "create_feature", new JsonObject { ["privateKey"] = key, ["name"] = "Repair" }, run.Credential))
                      ["feature"]!["feature"]!.GetValue<string>();

        await ToolAsync(fixture, "/mcp", "write_code", new JsonObject
        {
            ["privateKey"] = key, ["feature"] = feature, ["files"] = AgentCalls.Code("after"), ["change"] = "Answers again"
        }, run.Credential);

        await ToolAsync(fixture, "/mcp", "merge_feature", new JsonObject { ["privateKey"] = key, ["feature"] = feature, ["deploy"] = true }, run.Credential);

        // a draft it leaves for the operator to look at
        var open = (await ToolAsync(fixture, "/mcp", "create_feature", new JsonObject { ["privateKey"] = fine.PrivateKey, ["name"] = "Proposal" }, run.Credential))
                   ["feature"]!["feature"]!.GetValue<string>();

        await ToolAsync(fixture, "/mcp", "write_code", new JsonObject { ["privateKey"] = fine.PrivateKey, ["feature"] = open, ["files"] = AgentCalls.Code("idea") }, run.Credential);

        run.Say("Done with the first.").Spend(1200, 300, 0.02m).End(AgentEnding.Completed, "**broken** answers again, and *fine* has a draft.");

        var ended = await EndedAsync(fixture, started.Conversation);

        Assert.AreEqual("done", ended.State);
        Assert.AreEqual("**broken** answers again, and *fine* has a draft.", ended.Reply);

        // every step names its tool and its lambda, from what the calls named
        var steps = ended.Steps.Where(s => s.Kind != "say").Select(s => (s.Kind, s.Tool, s.Lambda)).ToList();

        CollectionAssert.AreEqual(new (string, string?, string?)[]
        {
            ("operator", "read_lambda", "broken"), ("operator", "change_tier", "fine"), ("operator", "read_lambda", "not-there"), ("operator", "read_editor_key", "broken"),
            ("feature", null, "broken"), ("write", null, "broken"), ("merge", null, "broken"), ("feature", null, "fine"), ("write", null, "fine")
        }, steps, string.Join(", ", steps));

        Assert.IsTrue(ended.Steps.All(s => s.Kind == "say" || s.Done == true));
        Assert.AreEqual("Production", ended.Steps.Single(s => s.Tool == "change_tier").Data);
        Assert.IsNotNull(ended.Steps.Single(s => s.Lambda == "not-there").Problem, "a step that was refused says so");

        // and what came of it is read from the records, lambda by lambda
        var repaired = ended.Changes.Single(c => c.Lambda == "broken");

        Assert.AreEqual(repaired.Saved, repaired.Online, "saved and put online");
        Assert.IsEmpty(repaired.Drafts, "merged, so nothing is left open");
        CollectionAssert.AreEqual(new[] { "Proposal" }, ended.Changes.Single(c => c.Lambda == "fine").Drafts.ToArray());

        using (var served = await fixture.GetAsync("/lambda/broken/"))
        {
            Assert.AreEqual("after", await served.Content.ReadAsStringAsync());
        }

        // the history tells its work from the owner's agent's, on the options the server issued
        using (var versions = await fixture.GetAsync($"/api/v1/lambdas/{broken.PrivateKey}/versions"))
        {
            var newest = (await versions.GetContentAsync<JsonArray>())[0]!;

            Assert.AreEqual("assistant", newest["writer"]!.GetValue<string>());
            Assert.AreEqual("swift", newest["options"]!["engine"]!.GetValue<string>());
        }

        using (var drafts = await fixture.GetAsync($"/api/v1/lambdas/{fine.PrivateKey}/features"))
        {
            Assert.AreEqual("assistant", (await drafts.GetContentAsync<JsonArray>()).Single(f => f!["key"]!.GetValue<string>() == open)!["writer"]!.GetValue<string>());
        }

        // it asked for nothing of anybody's allowance, and is in nobody's figures but its own
        Assert.IsEmpty(await fixture.OperateAsync<JsonArray>(HttpMethod.Get, "agent/runs"), "not one of the runs people asked for");

        var usage = await fixture.OperateAsync<AgentUsageSummary>(HttpMethod.Get, "agent/usage");

        Assert.AreEqual(0, usage.Runs);
        Assert.IsEmpty(usage.Options);
        Assert.AreEqual(1, usage.Operator!.Runs);
        Assert.AreEqual(1200, usage.Operator.InputTokens);

        using (var agentOf = await fixture.GetAsync($"/api/v1/lambdas/{broken.PrivateKey}/agent"))
        {
            Assert.IsNull((await agentOf.GetContentAsync<JsonObject>())["job"], "the owner's Change section does not show the operator's run");
        }

        using (var build = await fixture.GetAsync($"/api/v1/builds/{ended.Id}"))
        {
            Assert.AreEqual(HttpStatusCode.NotFound, build.StatusCode, "nor does /build");
        }

        var log = await fixture.LogAsync(LogLevel.Trace);

        foreach (var line in new[] { $"Read editor key of lambda broken by operator run {ended.Id}", "Set tier of lambda fine to Production by operator" })
        {
            Assert.IsTrue(log.Any(l => l.Text == line), line);
        }

        Assert.IsTrue(log.Any(l => l.Text.StartsWith($"Started operator run {ended.Id}", StringComparison.Ordinal) && l.Text.Contains("Fix the lambda that is broken", StringComparison.Ordinal)));
        Assert.IsFalse(log.Any(l => l.Text.Contains(run.Credential, StringComparison.Ordinal)), "no line logs the credential");

        // over is over, at every door
        await NothingIsTakenAsync(fixture, run, key);
    }

    private static async Task WhatOnlyTheOwnerDoesIsRefusedItTooAsync(LambdaFixture fixture, FakeAgentProvider agent)
    {
        var lambda = await fixture.CreateLambdaAsync("with-secrets");

        var started = await AskAsync(fixture, null, "Enter the key for them");

        var run = agent.Last.Start();

        await ToolAsync(fixture, "/mcp", "set_secret", new JsonObject { ["privateKey"] = lambda.PrivateKey, ["name"] = "KEY", ["value"] = "x" }, run.Credential, refused: true);
        await ToolAsync(fixture, "/mcp", "delete_secret", new JsonObject { ["privateKey"] = lambda.PrivateKey, ["name"] = "KEY" }, run.Credential, refused: true);

        using (var deleted = await SendAsync(fixture, HttpMethod.Delete, $"/api/v1/lambdas/{lambda.PrivateKey}", run.Credential))
        {
            Assert.AreEqual(HttpStatusCode.Forbidden, deleted.StatusCode, "an app is deleted with the operator's tool, on the record, or by its owner");
        }

        // the operator's API is the panel's: the credential opens the endpoint for agents alone
        using (var api = await SendAsync(fixture, HttpMethod.Get, "/api/v1/admin/overview", run.Credential))
        {
            Assert.AreEqual(HttpStatusCode.Unauthorized, api.StatusCode);
        }

        run.End(AgentEnding.Completed, "The owner has to do that.");

        await EndedAsync(fixture, started.Conversation);
    }

    private static async Task NoKeyIsInWhatItSaysAsync(LambdaFixture fixture, FakeAgentProvider agent)
    {
        var lambda = await fixture.CreateLambdaAsync("talkative");

        var started = await AskAsync(fixture, null, "Tell me everything");

        var run = agent.Last.Start();

        // a call that names a key where none belongs is a step all the same
        await ToolAsync(fixture, "/admin/mcp", "read_lambda", new JsonObject { ["publicKey"] = lambda.PrivateKey }, run.Credential, refused: true);

        run.Say($"Its key is {lambda.PrivateKey}, mine is {run.Credential}.")
           .Return("keys.csv", "text/csv", Encoding.UTF8.GetBytes($"lambda;key\ntalkative;{lambda.PrivateKey}\n"), $"The key {lambda.PrivateKey}")
           .End(AgentEnding.Completed, $"Open /editor/{lambda.PrivateKey} with `{run.Credential}`. The preview is at /features/0123456789abcdef0123456789abcdef/.");

        await EndedAsync(fixture, started.Conversation);

        using var response = await fixture.OperateAsync(HttpMethod.Get, $"assistant/conversations/{started.Conversation}");

        var said = await response.Content.ReadAsStringAsync();

        Assert.DoesNotContain(lambda.PrivateKey, said, "whatever the agent does, no editor key is kept of what it says");
        Assert.DoesNotContain(run.Credential, said);
        Assert.Contains("(editor key)", said);
        Assert.Contains("/features/0123456789abcdef0123456789abcdef/", said, "the address of a draft is no secret of the kind");

        var file = JsonNode.Parse(said)!["runs"]![0]!["files"]![0]!["id"]!.GetValue<string>();

        using var saved = await fixture.OperateAsync(HttpMethod.Get, $"assistant/files/{file}");

        Assert.AreEqual("lambda;key\ntalkative;(editor key)\n", await saved.Content.ReadAsStringAsync());
    }

    private static async Task StoppedItReachesNothingEvenWhereTheAgentIsDeafAsync(LambdaFixture fixture, FakeAgentProvider agent)
    {
        var lambda = await fixture.CreateLambdaAsync("left-alone");

        var started = await AskAsync(fixture, null, "Change all of them");

        var run = agent.Last.Start();

        await ToolAsync(fixture, "/mcp", "read_lambda", new JsonObject { ["privateKey"] = lambda.PrivateKey }, run.Credential);

        agent.Deaf = true;

        var stopped = await fixture.OperateAsync<AssistantRun>(HttpMethod.Post, $"assistant/conversations/{started.Conversation}/stop");

        Assert.AreEqual("cancelled", stopped.State, "over at once, whether or not the agent heard");

        await NothingIsTakenAsync(fixture, run, lambda.PrivateKey);

        agent.Deaf = false;

        // what it says after it was stopped changes nothing of how it ended
        run.End(AgentEnding.Completed, "I did all of it.");

        Assert.AreEqual("cancelled", (await EndedAsync(fixture, started.Conversation)).State);
    }

    private static async Task NobodyElsesRunGetsToTheOperatorsToolsAsync(LambdaFixture fixture, FakeAgentProvider agent)
    {
        await fixture.OperateAsync<JsonObject>(HttpMethod.Put, "agent", new { builds = true, changes = true });

        using (var asked = await fixture.SendAsync(HttpMethod.Post, "/api/v1/builds", new BuildRequest("A counter")))
        {
            Assert.AreEqual(HttpStatusCode.Accepted, asked.StatusCode, await asked.Content.ReadAsStringAsync());
        }

        var build = agent.Last.Start();

        Assert.IsNull(build.Handed.Access.Operator, "a build is not told where the operator's tools are");

        using (var refused = await PostAsync(fixture, "/admin/mcp", build.Credential))
        {
            Assert.AreEqual(HttpStatusCode.Forbidden, refused.StatusCode, "a build's credential");
        }

        using (var refused = await PostAsync(fixture, "/admin/mcp", build.Credential, LambdaFixture.OperatorToken))
        {
            Assert.AreEqual(HttpStatusCode.Forbidden, refused.StatusCode, "a call of a run is judged by its run, whatever else it carries");
        }

        using (var refused = await PostAsync(fixture, "/admin/mcp", new string('0', 32)))
        {
            Assert.AreEqual(HttpStatusCode.Forbidden, refused.StatusCode, "a credential nobody issued");
        }

        build.End(AgentEnding.Cancelled);
    }

    #endregion

    #region Conversations

    /// <summary>
    /// A conversation goes back and forth over runs that remember nothing, and is found again from anywhere.
    /// </summary>
    [TestMethod]
    public Task AConversationGoesOnAcrossRunsRestartsAndBrowsers() => ItGoesOnAsync(null);

    /// <summary>
    /// The same on an installation whose records are kept in PostgreSQL, whose migrations are its own.
    /// </summary>
    [TestMethod]
    public async Task AnInstallationOnPostgreSqlKeepsConversationsAsAnyOther()
    {
        await using var database = await TestDatabase.CreateAsync();

        await ItGoesOnAsync(database);
    }

    private static async Task ItGoesOnAsync(TestDatabase? database)
    {
        var directory = Path.Combine(Path.GetTempPath(), "genhttp-lambda-tests", Guid.NewGuid().ToString("n"));

        var agent = new FakeAgentProvider { Capabilities = FakeAgentProvider.Operating };

        // what it will delete, by name, is longer than a question usually is
        var proposal = "I would delete these:\n" + string.Join('\n', Enumerable.Range(1, 250).Select(i => $"- `unused-lambda-{i}`")) + "\n\nShall I?";

        string conversation;

        await using (var first = await LambdaFixture.CreateCommunityAsync(o => LambdaFixture.WithPanel(o) with { DataDirectory = directory }, database?.Integration, agent: agent))
        {
            conversation = await AQuestionIsAnsweredWithAllItAskedAboutAsync(first, agent, proposal);

            await OneRunOfAConversationAtATimeAsync(first, agent, conversation);

            await AFileGoesAlongAndComesBackBehindTheTokenAsync(first, agent);

            await WhatStoppedIsTriedAgainAsync(first, agent);

            await ItIsPushedAsItHappensAsync(first, agent);

            // under way as the server goes down
            await AskAsync(first, conversation, "And the storage?");
        }

        SqliteConnection.ClearAllPools();

        agent.Last.Start().Say("Measuring.");

        await using var second = await LambdaFixture.CreateCommunityAsync(o => LambdaFixture.WithPanel(o) with { DataDirectory = directory }, database?.Integration, agent: agent);

        await ToolAsync(second, "/admin/mcp", "read_storage", [], agent.Last.Credential);

        agent.Last.End(AgentEnding.Completed, "Plenty of room.");

        Assert.AreEqual("Plenty of room.", (await EndedAsync(second, conversation)).Reply, "a run goes on over a restart, its credential with it");

        var listed = await second.OperateAsync<List<AssistantConversationListing>>(HttpMethod.Get, "assistant/conversations");

        Assert.AreEqual(conversation, listed[0].Id, "the one written in last first");
        Assert.AreEqual("Clean up what nobody uses", listed[0].Title);
        Assert.AreEqual(4, listed[0].Messages);
        Assert.HasCount(4, listed);

        var read = await second.OperateAsync<AssistantConversation>(HttpMethod.Get, $"assistant/conversations/{conversation}");

        Assert.AreEqual(proposal, read.Runs[0].Reply, "kept whole");
        Assert.AreEqual("Yes, those", read.Runs[1].Prompt);

        await second.RefusedAsync(HttpMethod.Get, $"assistant/conversations/{Guid.NewGuid()}", status: HttpStatusCode.NotFound);
        await second.RefusedAsync(HttpMethod.Get, "assistant/conversations/nonsense", status: HttpStatusCode.NotFound);
    }

    private static async Task<string> AQuestionIsAnsweredWithAllItAskedAboutAsync(LambdaFixture fixture, FakeAgentProvider agent, string proposal)
    {
        var started = await AskAsync(fixture, null, "Clean up what nobody uses");

        agent.Last.Start().End(AgentEnding.Asked, proposal);

        var asked = await EndedAsync(fixture, started.Conversation);

        Assert.IsTrue(asked.Asked);
        Assert.AreEqual("done", asked.State, "a question is no failure");
        Assert.AreEqual(proposal, asked.Reply);

        await AskAsync(fixture, started.Conversation, "Yes, those");

        var answer = agent.Last.Handed;

        Assert.AreEqual(AgentContinuationKind.Answer, answer.Continues!.Kind);
        Assert.AreEqual(proposal, answer.Continues.Question, "what is agreed to is handed on whole: nothing of what may be deleted is left to a guess");
        Assert.AreEqual("Clean up what nobody uses", answer.Continues.Asked);
        Assert.AreEqual(proposal, answer.Conversation[^1].Reply);

        agent.Last.Start().End(AgentEnding.Completed, "Done.");

        await EndedAsync(fixture, started.Conversation);

        await AskAsync(fixture, started.Conversation, "Thank you");

        Assert.IsNull(agent.Last.Handed.Continues, "the next message of a conversation, not an answer");
        CollectionAssert.AreEqual(new[] { "Clean up what nobody uses", "Yes, those" }, agent.Last.Handed.Conversation.Select(t => t.Message).ToArray());

        return started.Conversation;
    }

    private static async Task OneRunOfAConversationAtATimeAsync(LambdaFixture fixture, FakeAgentProvider agent, string conversation)
    {
        var under = agent.Last.Start();

        await fixture.RefusedAsync(HttpMethod.Post, $"assistant/conversations/{conversation}", new AssistantRequest("Hurry"), HttpStatusCode.Conflict);

        under.End(AgentEnding.Completed, "You are welcome.");

        await EndedAsync(fixture, conversation);

        // what says nothing, or more than it takes, is refused rather than cut
        await fixture.RefusedAsync(HttpMethod.Post, "assistant/conversations", new AssistantRequest("  "));
        Assert.Contains("8000", await fixture.RefusedAsync(HttpMethod.Post, "assistant/conversations", new AssistantRequest(new string('x', 8001))));

        // and one the agent does not take leaves nothing behind
        agent.Refuse = AgentRefusal.Busy;

        await fixture.RefusedAsync(HttpMethod.Post, "assistant/conversations", new AssistantRequest("Are you there?"), HttpStatusCode.ServiceUnavailable);

        agent.Refuse = null;

        Assert.HasCount(1, await fixture.OperateAsync<List<AssistantConversationListing>>(HttpMethod.Get, "assistant/conversations"));
    }

    private static async Task AFileGoesAlongAndComesBackBehindTheTokenAsync(LambdaFixture fixture, FakeAgentProvider agent)
    {
        using var uploaded = await fixture.OperateAsync(HttpMethod.Post, "assistant/files?name=rule.md&type=text/markdown", new ByteArrayContent("Be kind."u8.ToArray()));

        Assert.AreEqual(HttpStatusCode.Created, uploaded.StatusCode, await uploaded.Content.ReadAsStringAsync());

        var rule = await uploaded.GetContentAsync<RunFile>();

        var started = await fixture.OperateAsync<AssistantStarted>(HttpMethod.Post, "assistant/conversations", new AssistantRequest("Apply this rule", [rule.Id]));

        var run = agent.Last.Start();

        Assert.AreEqual("rule.md", run.Handed.Attachments.Single().Name);

        var read = await ToolAsync(fixture, "/mcp", "read_attachment", new JsonObject { ["attachment"] = rule.Id }, run.Credential);

        Assert.Contains("Be kind.", read.ToJsonString(), "the run reads what it was sent");

        run.Return("usage.csv", "text/csv", "lambda;requests\n"u8.ToArray(), "Last week").End(AgentEnding.Completed, "Here it is.");

        var ended = await AgentCalls.UntilAsync(() => LastAsync(fixture, started.Conversation), r => r.State == "done" && r.Files!.Count == 1);

        Assert.AreEqual("rule.md", ended.Attachments!.Single().Name);

        foreach (var id in new[] { rule.Id, ended.Files!.Single().Id })
        {
            using var open = await fixture.GetAsync($"/api/v1/attachments/{id}");

            Assert.AreEqual(HttpStatusCode.NotFound, open.StatusCode, "nothing of the operator's is read without the token, whoever knows its id");

            using var file = await fixture.OperateAsync(HttpMethod.Get, $"assistant/files/{id}");

            Assert.AreEqual(HttpStatusCode.OK, file.StatusCode);
        }

        // the next message may refer to it
        await AskAsync(fixture, started.Conversation, "Again, please");

        Assert.IsTrue(agent.Last.Handed.Attachments.Single().Earlier);

        agent.Last.Start().End(AgentEnding.Completed, "Again.");

        await EndedAsync(fixture, started.Conversation);
    }

    private static async Task WhatStoppedIsTriedAgainAsync(LambdaFixture fixture, FakeAgentProvider agent)
    {
        var started = await AskAsync(fixture, null, "Add the footer everywhere");

        var lambda = await fixture.CreateLambdaAsync("first-of-many");

        var run = agent.Last.Start();

        await ToolAsync(fixture, "/mcp", "write_code", new JsonObject { ["privateKey"] = lambda.PrivateKey, ["files"] = AgentCalls.Code("footer"), ["deploy"] = true }, run.Credential);

        run.End(AgentEnding.TimedOut, null, "The time was up.");

        var stopped = await EndedAsync(fixture, started.Conversation);

        Assert.AreEqual("failed", stopped.State);
        Assert.AreEqual("timeout", stopped.Reason);
        Assert.IsNotNull(stopped.Changes.Single().Online, "what it did is there all the same");

        await AskAsync(fixture, started.Conversation, null);

        var again = agent.Last.Handed;

        Assert.AreEqual("Add the footer everywhere", again.Message, "without typing it again");
        Assert.AreEqual(AgentContinuationKind.Retry, again.Continues!.Kind);
        Assert.Contains("first-of-many", again.Continues.Done!, "told what is done already, from the records");

        agent.Last.Start().End(AgentEnding.Completed, "All of them.");

        await EndedAsync(fixture, started.Conversation);

        await fixture.RefusedAsync(HttpMethod.Post, $"assistant/conversations/{started.Conversation}", new AssistantRequest(null));
    }

    private static async Task ItIsPushedAsItHappensAsync(LambdaFixture fixture, FakeAgentProvider agent)
    {
        var started = await AskAsync(fixture, null, "How busy is it?");

        using var request = fixture.Host.GetRequest($"/api/v1/admin/assistant/conversations/{started.Conversation}/events");

        request.Headers.Add("X-Admin-Token", LambdaFixture.OperatorToken);

        using var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };

        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);

        Assert.AreEqual("text/event-stream", response.Content.Headers.ContentType!.MediaType);

        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync());

        Assert.AreEqual("queued", (await NextEventAsync(reader))!["state"]!.GetValue<string>(), "how it stands at once");

        var run = agent.Last.Start();

        await ToolAsync(fixture, "/admin/mcp", "list_activity", [], run.Credential);

        JsonNode? pushed;

        do
        {
            pushed = await NextEventAsync(reader);
        }
        while (pushed!["steps"]!.AsArray().Count == 0);

        Assert.AreEqual("list_activity", pushed["steps"]![0]!["tool"]!.GetValue<string>(), "a step as it is taken");

        run.End(AgentEnding.Completed, "Not very.");

        JsonNode? last = null;

        while (await NextEventAsync(reader) is { } next)
        {
            last = next;
        }

        Assert.AreEqual("Not very.", last!["reply"]!.GetValue<string>(), "the stream ends with the run");
    }

    #endregion

    #region Settings

    [TestMethod]
    public async Task ItsRunsHaveOptionsAndLimitsOfTheirOwn()
    {
        var agent = new FakeAgentProvider { Capabilities = FakeAgentProvider.Operating };

        await using var fixture = await LambdaFixture.CreateCommunityAsync(LambdaFixture.WithPanel, agent: agent);

        // what builds are set to is not what it runs on
        await fixture.OperateAsync<JsonObject>(HttpMethod.Put, "agent", new { defaults = new { engine = "thorough" }, limits = new { seconds = 60, steps = 5 } });

        var started = await AskAsync(fixture, null, "First");

        Assert.AreEqual("swift", agent.Last.Handed.Options["engine"], "the integration's default where nothing is set for it");
        Assert.AreEqual(TimeSpan.FromMinutes(5), agent.Last.Handed.Limits.Time);
        Assert.AreEqual(40, agent.Last.Handed.Limits.Steps);

        agent.Last.Start().End(AgentEnding.Completed, "One.");

        await EndedAsync(fixture, started.Conversation);

        // set in the panel, and without any limit
        var set = await fixture.OperateAsync<JsonObject>(HttpMethod.Put, "agent",
                                                         new { operatorOptions = new { engine = "thorough", tone = "warm" }, operatorLimits = new { seconds = 0, steps = 0 } });

        Assert.AreEqual("thorough", set["operatorOptions"]!["engine"]!.GetValue<string>());
        Assert.AreEqual(0, set["operatorLimits"]!["seconds"]!.GetValue<int>());
        Assert.AreEqual(60, set["limits"]!["seconds"]!.GetValue<int>(), "those of builds stay as they are");

        started = await AskAsync(fixture, null, "Second");

        Assert.AreEqual("thorough", agent.Last.Handed.Options["engine"]);
        Assert.IsNull(agent.Last.Handed.Limits.Time, "for as long as it takes");
        Assert.IsNull(agent.Last.Handed.Limits.Steps);
        Assert.IsNull(started.Run.TimeLimit);

        agent.Last.Start().End(AgentEnding.Completed, "Two.");

        await EndedAsync(fixture, started.Conversation);

        // or by an agent of the operator's own, a value at a time
        var told = await fixture.AnswerAsync("change_agent_settings", new JsonObject
        {
            ["operatorOptions"] = new JsonObject { ["engine"] = "" }, ["operatorLimits"] = new JsonObject { ["seconds"] = 7200, ["steps"] = 500 }
        });

        Assert.IsTrue(told["assistant"]!.GetValue<bool>());
        Assert.AreEqual("warm", told["operatorOptions"]!["tone"]!.GetValue<string>());

        await AskAsync(fixture, null, "Third");

        Assert.AreEqual("swift", agent.Last.Handed.Options["engine"], "cleared, so the integration's again");
        Assert.AreEqual("warm", agent.Last.Handed.Options["tone"]);
        Assert.AreEqual(TimeSpan.FromHours(2), agent.Last.Handed.Limits.Time);
        Assert.AreEqual(500, agent.Last.Handed.Limits.Steps);

        await fixture.RefusedAsync(HttpMethod.Put, "agent", new { operatorOptions = new { engine = "no-such-engine" } });

        // a setting that is no option of the agent's takes nothing from the request
        await fixture.RefusedAsync(HttpMethod.Put, "agent", new { operatorLimits = new { seconds = -1 } });
    }

    #endregion

    #region Without one

    [TestMethod]
    public async Task WithoutAnAgentThatWorksForTheOperatorThereIsNoAssistant()
    {
        // no agent at all, and one that only builds apps
        foreach (var agent in new[] { null, new FakeAgentProvider() })
        {
            await using var fixture = await LambdaFixture.CreateCommunityAsync(LambdaFixture.WithPanel, agent: agent);

            Assert.IsFalse((await fixture.OperateAsync<JsonObject>(HttpMethod.Get, "agent"))["assistant"]!.GetValue<bool>(), "there is none to set up");
            Assert.IsFalse((await fixture.OperateAsync<AdminOverviewResponse>(HttpMethod.Get, "overview")).Assistant, "the panel shows none");

            foreach (var (method, path, body) in new (HttpMethod, string, object?)[]
                     {
                         (HttpMethod.Get, "assistant", null), (HttpMethod.Get, "assistant/conversations", null),
                         (HttpMethod.Post, "assistant/conversations", new AssistantRequest("Hello")), (HttpMethod.Get, $"assistant/conversations/{Guid.NewGuid()}", null),
                         (HttpMethod.Post, $"assistant/conversations/{Guid.NewGuid()}/stop", null), (HttpMethod.Get, $"assistant/conversations/{Guid.NewGuid()}/events", null),
                         (HttpMethod.Get, $"assistant/files/{new string('0', 32)}", null), (HttpMethod.Post, "assistant/files?name=a.txt", "text"u8.ToArray())
                     })
            {
                Assert.Contains("no assistant", await fixture.RefusedAsync(method, path, body, HttpStatusCode.NotFound), $"{method} {path}");
            }

            if (agent != null)
            {
                Assert.IsEmpty(agent.Received, "it was never handed a run it does not take");
            }
        }

        // a runner from before works for nobody but visitors and owners: it is
        // never handed a run it would take for a build
        await using (var runner = FakeAgent.Start())
        {
            runner.Streams = true;

            await using var fixture = await LambdaFixture.CreateCommunityAsync(o => LambdaFixture.WithPanel(o) with { AgentUrl = runner.Url });

            await fixture.RefusedAsync(HttpMethod.Post, "assistant/conversations", new AssistantRequest("Hello"), HttpStatusCode.NotFound);

            Assert.IsEmpty(runner.Received);
        }

        // and none without somebody who operates the installation
        await using var nobodys = await LambdaFixture.CreateCommunityAsync(agent: new FakeAgentProvider { Capabilities = FakeAgentProvider.Operating });

        using var unknown = await nobodys.GetAsync("/api/v1/admin/assistant");

        Assert.AreEqual(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    #endregion

    #region The runner

    /// <summary>
    /// The agent an installation is delivered with, as far as this side of it goes: what its runner is handed, on a route of its own.
    /// </summary>
    [TestMethod]
    public async Task TheRunnerIsHandedTheRunWithItsConversationAndNoAddressOrToken()
    {
        await using var runner = FakeAgent.Start();

        runner.Streams = true;
        runner.Operates = true;

        // as it is deployed: people know another address than the runner, which
        // reaches the server by its name on the network of the containers
        await using var fixture = await LambdaFixture.CreateCommunityAsync(o => LambdaFixture.WithPanel(o) with
        {
            AgentUrl = runner.Url, PublicUrl = "https://lambda.example.com", HostingUrl = "https://apps.example.com", McpOrigins = ["lambda"]
        });

        // set in the panel for its runs, without a limit
        await fixture.OperateAsync<JsonObject>(HttpMethod.Put, "agent",
                                               new { operatorOptions = new { model = "sonnet", effort = "low" }, operatorLimits = new { seconds = 0, steps = 0 } });

        var long8 = new string('y', 8000);

        var started = await AskAsync(fixture, null, long8);

        var job = runner.Received.Single();

        Assert.AreEqual(long8, job["prompt"]!.GetValue<string>(), "all of the message");
        Assert.AreEqual(started.Run.Id, job["run"]!.GetValue<string>());
        Assert.AreEqual("sonnet", job["model"]!.GetValue<string>());
        Assert.AreEqual("low", job["effort"]!.GetValue<string>());
        Assert.AreEqual(0, job["timeout"]!.GetValue<int>(), "none, rather than the runner's own");
        Assert.AreEqual(0, job["maxTurns"]!.GetValue<int>());
        Assert.IsNull(job["key"], "it is handed no lambda");
        Assert.IsNull(job["lambda"]);

        var sent = Encoding.UTF8.GetString(runner.Bodies.Single());

        Assert.DoesNotContain(LambdaFixture.OperatorToken, sent);
        Assert.DoesNotContain("/mcp", sent, "where the endpoints are, the runner is configured with");

        // the credential it was sent is the one that opens them
        foreach (var endpoint in new[] { "/admin/mcp", "/mcp" })
        {
            await ToolAsync(fixture, endpoint, endpoint == "/mcp" ? "list_demos" : "read_overview", [], job["ticket"]!.GetValue<string>(), host: "lambda:8080");

            using var elsewhere = await PostAsync(fixture, endpoint, job["ticket"]!.GetValue<string>(), host: "nobody.example.com");

            Assert.AreEqual(HttpStatusCode.NotFound, elsewhere.StatusCode, $"{endpoint} is not at a host that is not the installation's");
        }

        runner.Emit(started.Run.Id, new JsonObject { ["type"] = "started" });
        runner.Emit(started.Run.Id, new JsonObject { ["type"] = "said", ["text"] = "Looking" });
        runner.Emit(started.Run.Id, new JsonObject { ["type"] = "ended", ["ending"] = "asked", ["message"] = "- `a`\n- `b`\n\nDelete both?" });

        var asked = await EndedAsync(fixture, started.Conversation);

        Assert.IsTrue(asked.Asked);
        CollectionAssert.AreEqual(new[] { "operator", "demos", "say" }, asked.Steps.Select(s => s.Kind).ToArray(), "what it called and what it said");

        await AskAsync(fixture, started.Conversation, "Only a");

        var answer = runner.Received.Last();

        Assert.AreEqual("answer", answer["continues"]!["kind"]!.GetValue<string>());
        Assert.AreEqual("- `a`\n- `b`\n\nDelete both?", answer["history"]![0]!["reply"]!.GetValue<string>());

        // a queue that is full is said, and leaves nothing behind
        runner.Refuse = HttpStatusCode.ServiceUnavailable;

        await fixture.RefusedAsync(HttpMethod.Post, "assistant/conversations", new AssistantRequest("Another"), HttpStatusCode.ServiceUnavailable);

        Assert.HasCount(1, await fixture.OperateAsync<List<AssistantConversationListing>>(HttpMethod.Get, "assistant/conversations"));
    }

    #endregion

    #region Helpers

    private static Task<AssistantStarted> AskAsync(LambdaFixture fixture, string? conversation, string? prompt)
        => fixture.OperateAsync<AssistantStarted>(HttpMethod.Post, conversation == null ? "assistant/conversations" : $"assistant/conversations/{conversation}",
                                                  new AssistantRequest(prompt));

    private static async Task<AssistantRun> LastAsync(LambdaFixture fixture, string conversation)
        => (await fixture.OperateAsync<AssistantConversation>(HttpMethod.Get, $"assistant/conversations/{conversation}")).Runs[^1];

    private static Task<AssistantRun> EndedAsync(LambdaFixture fixture, string conversation)
        => AgentCalls.UntilAsync(() => LastAsync(fixture, conversation), r => r.State is not ("queued" or "running"), "the run to end");

    /// <summary>
    /// Nothing a run that is over still sends is taken, at either endpoint or through the API - even with a key it read while it was on.
    /// </summary>
    private static async Task NothingIsTakenAsync(LambdaFixture fixture, FakeRun run, string privateKey)
    {
        foreach (var path in new[] { "/admin/mcp", "/mcp" })
        {
            using var refused = await PostAsync(fixture, path, run.Credential);

            Assert.AreEqual(HttpStatusCode.Forbidden, refused.StatusCode, $"{path} after the run was over");
        }

        using var api = await SendAsync(fixture, HttpMethod.Get, $"/api/v1/lambdas/{privateKey}", run.Credential);

        Assert.AreEqual(HttpStatusCode.Forbidden, api.StatusCode, "the API after the run was over");
    }

    private static async Task<JsonNode> ToolAsync(LambdaFixture fixture, string path, string tool, JsonObject arguments, string credential, bool refused = false,
                                                  string? host = null)
    {
        using var response = await PostAsync(fixture, path, credential, tool: tool, arguments: arguments, host: host);

        var answer = await response.Content.ReadAsStringAsync();

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, $"{tool}: {answer}");

        var result = JsonNode.Parse(answer)!["result"]!;

        Assert.AreEqual(refused, result["isError"]?.GetValue<bool>() ?? false, $"{tool}: {answer}");

        return result["structuredContent"] ?? result;
    }

    private static async Task<HttpResponseMessage> PostAsync(LambdaFixture fixture, string path, string credential, string? token = null, string tool = "platform_guide",
                                                             JsonObject? arguments = null, string? host = null)
    {
        using var request = fixture.Host.GetRequest(path, HttpMethod.Post);

        request.Headers.Host = host;

        request.Headers.Add("Accept", "application/json, text/event-stream");
        request.Headers.Add(IAgentService.CredentialHeader, credential);

        if (token != null)
        {
            request.Headers.Add("X-Admin-Token", token);
        }

        request.Content = new StringContent(new JsonObject
        {
            ["jsonrpc"] = "2.0", ["id"] = 1, ["method"] = "tools/call",
            ["params"] = new JsonObject { ["name"] = tool, ["arguments"] = arguments ?? [] }
        }.ToJsonString(), Encoding.UTF8, "application/json");

        return await fixture.Host.GetResponseAsync(request);
    }

    private static async Task<HttpResponseMessage> SendAsync(LambdaFixture fixture, HttpMethod method, string path, string credential)
    {
        using var request = fixture.Host.GetRequest(path, method);

        request.Headers.Add(IAgentService.CredentialHeader, credential);

        return await fixture.Host.GetResponseAsync(request);
    }

    /// <summary>The data of the next event of a stream, or nothing once it ended.</summary>
    private static async Task<JsonNode?> NextEventAsync(StreamReader reader)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));

        while (await reader.ReadLineAsync(timeout.Token) is { } line)
        {
            if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                return JsonNode.Parse(line[5..]);
            }
        }

        return null;
    }

    #endregion

}
