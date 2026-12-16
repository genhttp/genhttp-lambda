using System.Net;
using System.Text.Json.Nodes;

using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Rest.Model;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Deployment.Model;
using GenHTTP.Lambda.Services.UsageReports;
using GenHTTP.Lambda.Tests.Infrastructure;

using GenHTTP.Testing;

using Microsoft.Extensions.DependencyInjection;

namespace GenHTTP.Lambda.Tests.Capabilities;

/// <summary>
/// What a lambda may use beyond its code, as an agent and its user come to
/// it: read before there is a lambda, where it stands for one, asked for and
/// decided, switched on, and what it kept deleted by the owner alone.
/// </summary>
/// <remarks>
/// Told with a capability of the host's that is off until switched on, the
/// way a system that keeps something of a lambda's would be - the built-in
/// ones are told by the tests of their own kind.
/// </remarks>
[TestClass]
public sealed class CapabilityDoorTests
{

    private const string Counting = "return Inline.Create().Get(async () => OrderFormat.Of(await Orders.CountAsync()));";

    [TestMethod]
    public async Task ACapabilityIsReadAskedForDecidedSwitchedOnAndLetGoOfThroughEveryDoor()
    {
        var orders = new OrdersCapability(enabledByDefault: false);

        await using var collector = FakeCollector.Start();

        await using var fixture = await LambdaFixture.CreateWithCapabilityAsync(orders, o => LambdaFixture.WithPanel(o) with { UsageReportUrl = collector.Url });

        await WhatNoTierOffersIsNotAnnouncedAsync(fixture);

        await TheOperatorSetsWhatTheTiersAllowAsync(fixture);

        await WhatIsOfferedIsReadBeforeThereIsALambdaAsync(fixture);

        var lambda = await fixture.CreateLambdaAsync("shop");

        var id = (await fixture.Lambdas.GetIdAsync(lambda.PrivateKey))!.Value;

        await AnAgentAsksAndTheOperatorDecidesAsync(fixture, lambda);

        await SwitchedOnItIsUsedFromTheNextRequestAsync(fixture, orders, lambda, id);

        await WhatIsHadIsCountedWithoutNamingItAsync(fixture, collector);

        await TakenAwayWhatItKeptIsTheOwnersToDeleteAsync(fixture, orders, lambda, id);

        await ATierThatDoesNotOfferItSaysWhichDoesAsync(fixture);

        await WhatThePlatformBringsIsDecidedAlikeAsync(fixture);
    }

    #region Scenarios

    /// <summary>
    /// The operator lets the sandbox ask for it and production have it - and
    /// is refused what could not work: asking where nobody could ask, a tier
    /// or a rule there is none of, a capability that is not installed.
    /// </summary>
    private static async Task TheOperatorSetsWhatTheTiersAllowAsync(LambdaFixture fixture)
    {
        var before = (await OperatorJsonAsync<List<AdminCapability>>(fixture, "/api/v1/admin/capabilities")).Single(c => c.Id == OrdersCapability.Key);

        Assert.IsFalse(before.Offered, "the operator sees what no tier offers, and that it is disabled");
        Assert.IsFalse(before.BuiltIn);
        Assert.IsTrue(before.Stateful);
        Assert.AreEqual("Deny", before.Rules["Sandbox"]);
        CollectionAssert.AreEquivalent(new[] { "Sandbox", "Production" }, before.Askable, "ask is offered only where an owner could ask");

        foreach (var (rules, why) in new (Dictionary<string, string>, string)[]
                 {
                     (new() { ["System"] = "Ask" }, "nobody asks for a lambda of the system"),
                     (new() { ["Demo"] = "Ask" }, "nor for a demo"),
                     (new() { ["Gold"] = "Allow" }, "a tier there is none of"),
                     (new() { ["Sandbox"] = "Maybe" }, "a rule there is none of")
                 })
        {
            using var refused = await fixture.SendAsOperatorAsync(HttpMethod.Put, $"/api/v1/admin/capabilities/{OrdersCapability.Key}", new AdminCapabilityRules(rules));

            Assert.AreEqual(HttpStatusCode.BadRequest, refused.StatusCode, why);
        }

        using (var unknown = await fixture.SendAsOperatorAsync(HttpMethod.Put, "/api/v1/admin/capabilities/invoices", new AdminCapabilityRules(new() { ["Sandbox"] = "Allow" })))
        {
            Assert.AreEqual(HttpStatusCode.NotFound, unknown.StatusCode, "what is not installed has no rules");
        }

        var saved = await OperatorJsonAsync<AdminCapability>(fixture, $"/api/v1/admin/capabilities/{OrdersCapability.Key}", HttpMethod.Put,
                                                             new AdminCapabilityRules(new() { ["Sandbox"] = "Ask", ["Production"] = "Allow" }));

        Assert.AreEqual("Ask", saved.Rules["Sandbox"]);
        Assert.AreEqual("Allow", saved.Rules["Production"]);
        Assert.AreEqual("Deny", saved.Rules["System"], "a tier left out keeps its rule");
        Assert.IsTrue(saved.Offered && saved.Saved, "offered now, as the operator saved it");
    }

    /// <summary>
    /// A capability installed but offered in no tier is not one to plan for:
    /// neither the guide nor a lambda's capabilities name it - its contract
    /// is still read where somebody asks for it by name.
    /// </summary>
    private static async Task WhatNoTierOffersIsNotAnnouncedAsync(LambdaFixture fixture)
    {
        var offered = await ListAsync(fixture);

        Assert.IsFalse(offered.Any(c => c.Id == OrdersCapability.Key), "offered in no tier, it is not listed");
        CollectionAssert.IsSubsetOf(new[] { "database", "workspace", "secrets", "connectivity" }, offered.Select(c => c.Id).ToList(), "the platform's own are");

        var table = Guide.Section(await Guide.ReadAsync(fixture), "capabilities");

        Assert.DoesNotContain("| orders |", table, "the guide does not announce what no lambda may have");
        Assert.Contains("| connectivity |", table, "but every capability some tier has");

        var lambda = await fixture.CreateLambdaAsync("plain");

        var read = (await ToolAsync(fixture, "read_lambda", new JsonObject { ["privateKey"] = lambda.PrivateKey }));

        Assert.IsNull(read["capabilities"]!["orders"], "nor does a lambda that neither has it nor asked for it");
        Assert.IsNotNull(read["capabilities"]!["database"], "while it lists the rest");

        var named = (await ToolAsync(fixture, "read_capability", new JsonObject { ["capability"] = "orders" }));

        Assert.AreEqual("Deny", named["tiers"]!["Sandbox"]!.GetValue<string>(), "read by name, it says no tier has it");

        var mistaken = await ToolAsync(fixture, "read_capability", new JsonObject { ["capability"] = "order" }, allowError: true);

        Assert.Contains("database", Said(mistaken), "a name not there is answered with those there are");
        Assert.DoesNotContain("orders", Said(mistaken), "which do not include one no tier offers");
    }

    /// <summary>
    /// An agent learns what there is from the guide, and what one capability
    /// offers before anything was asked or allowed - through MCP as through
    /// the REST API, neither needing a key.
    /// </summary>
    private static async Task WhatIsOfferedIsReadBeforeThereIsALambdaAsync(LambdaFixture fixture)
    {
        var guide = await Guide.ReadAsync(fixture);

        var table = Guide.Section(guide, "capabilities");

        Assert.Contains("| orders | The orders of the shop, as its order system keeps them. | ask | yes | no |", table,
                        "the guide's table says what it is and what each tier allows");
        Assert.Contains("request_capability", table, "and how to ask for it");
        Assert.IsLessThan(28_000, System.Text.Encoding.UTF8.GetByteCount(guide), "and the guide stays within what an agent reads in one go");

        var read = (await ToolAsync(fixture, "read_capability", new JsonObject { ["capability"] = "Orders" }));

        Assert.AreEqual("orders", read["capability"]!.GetValue<string>(), "named in any case");
        Assert.AreEqual("The orders of the shop: `await Orders.CountAsync()`.", read["guide"]!.GetValue<string>(), "its contract, before it was asked for");
        Assert.AreEqual("which orders the app shows, and to whom", read["requestHint"]!.GetValue<string>(), "and what to say asking for it");
        Assert.AreEqual("Ask", read["tiers"]!["Sandbox"]!.GetValue<string>());
        Assert.AreEqual("Allow", read["tiers"]!["Production"]!.GetValue<string>());
        Assert.IsTrue(read["stateful"]!.GetValue<bool>(), "it keeps data");
        Assert.IsFalse(read["enabledByDefault"]!.GetValue<bool>(), "and is off until switched on");

        var unknown = await ToolAsync(fixture, "read_capability", new JsonObject { ["capability"] = "mainframe" }, allowError: true);

        Assert.IsTrue(unknown["isError"]?.GetValue<bool>() ?? false, "a capability that is not installed is not made up");
        Assert.Contains("orders", unknown.ToJsonString(), "and the answer names those there are");

        var described = await JsonAsync<CapabilityResponse>(fixture, "/api/v1/capabilities/orders");

        Assert.AreEqual("The orders of the shop: `await Orders.CountAsync()`.", described.Guide, "the REST API reads the same");
        Assert.AreEqual("Ask", described.Tiers["Sandbox"]);

        // the orders are what they are; where the lambda connects is its code's to choose
        Assert.IsNull(read["chooses"]?.GetValue<string>(), "a capability that reaches what is fixed says it chooses nothing");

        var connects = await ToolAsync(fixture, "read_capability", new JsonObject { ["capability"] = "connectivity" });

        Assert.Contains("which servers it connects to", connects["chooses"]!.GetValue<string>(), "one through which the lambda chooses what it reaches says what");
        Assert.AreEqual(connects["chooses"]!.GetValue<string>(), (await JsonAsync<CapabilityResponse>(fixture, "/api/v1/capabilities/connectivity")).Chooses,
                        "the REST API says the same");

        var listed = (await ListAsync(fixture)).Single(c => c.Id == OrdersCapability.Key);

        Assert.IsNull(listed.Guide, "the listing leaves the guides out, which are long");
        Assert.IsFalse(listed.BuiltIn);

        using var missing = await fixture.GetAsync("/api/v1/capabilities/mainframe");

        Assert.AreEqual(HttpStatusCode.NotFound, missing.StatusCode);
    }

    /// <summary>
    /// The code that needs it is refused and says so; the agent reads why,
    /// asks with its user's yes, and the operator declines and then allows -
    /// each answer saying what to do next.
    /// </summary>
    private static async Task AnAgentAsksAndTheOperatorDecidesAsync(LambdaFixture fixture, LambdaResponse lambda)
    {
        var standing = await StandingAsync(fixture, lambda.PrivateKey);

        Assert.AreEqual("Requestable", standing["state"]!.GetValue<string>(), "a sandbox lambda may ask for it");
        Assert.AreEqual("which orders the app shows, and to whom", standing["requestHint"]!.GetValue<string>(), "and is told what to say");
        Assert.IsFalse(standing["uses"]!.GetValue<bool>(), "its code does not use it yet");

        var refused = await DeployAsync(fixture, lambda.PrivateKey, Counting);

        Assert.IsFalse(refused.Success);
        Assert.IsTrue(refused.Diagnostics.Any(d => d.Id == "LAMBDA0004" && d.Message.Contains("request_capability 'orders'")),
                      "refused, saying how to ask: " + string.Join("; ", refused.Diagnostics.Select(d => $"{d.Id} {d.Message}")));

        standing = await StandingAsync(fixture, lambda.PrivateKey);

        Assert.IsTrue(standing["uses"]!.GetValue<bool>(), "its newest version uses it");
        Assert.Contains("Tell the user", standing["next"]!.GetValue<string>(), "so it is told to tell the user, and how to ask");

        var enabled = await ToolAsync(fixture, "enable_capability", new JsonObject { ["privateKey"] = lambda.PrivateKey, ["capability"] = "orders" }, allowError: true);

        Assert.IsTrue(enabled["isError"]?.GetValue<bool>() ?? false, "what the lambda may not use is not switched on");
        Assert.Contains("request_capability", enabled.ToJsonString(), "and the refusal says how to ask");

        using (var put = await fixture.SendAsync(HttpMethod.Put, $"/api/v1/lambdas/{lambda.PrivateKey}/capabilities/orders"))
        {
            Assert.AreEqual(HttpStatusCode.Forbidden, put.StatusCode, "at either door");
        }

        var asked = (await ToolAsync(fixture, "request_capability", new JsonObject
        {
            ["privateKey"] = lambda.PrivateKey,
            ["capability"] = "orders",
            ["purpose"] = "the number of open orders, on the owner's dashboard"
        }));

        Assert.AreEqual("Pending", asked["entry"]!["state"]!.GetValue<string>());
        Assert.AreEqual("the number of open orders, on the owner's dashboard", asked["entry"]!["purpose"]!.GetValue<string>());
        Assert.Contains("tell the user", asked["next"]!.GetValue<string>(), "an agent tells its user rather than waits");

        var queue = await OperatorJsonAsync<AdminCapabilityRequests>(fixture, $"/api/v1/admin/capabilities/requests?capability={OrdersCapability.Key}");

        var waiting = queue.Requested.Single(g => g.PublicKey == "shop");

        Assert.AreEqual("the number of open orders, on the owner's dashboard", waiting.Purpose, "the operator reads what it is for");
        Assert.AreEqual("Ask", waiting.Rule, "and that its tier asks");
        Assert.IsTrue(waiting.Stateful, "and that it keeps data, which room could be given for");

        var counted = await OperatorJsonAsync<AdminOverviewResponse>(fixture, "/api/v1/admin/overview");

        Assert.AreEqual(1, counted.Attention.RequestsWaiting, "the dashboard says a request waits");
        Assert.IsNotNull(counted.Attention.RequestsWaitingSince);

        // declined, with a word for the owner - and asked again, it waits anew
        await DecideAsync(fixture, "shop", new CapabilityDecision(false, "Tell me which customers see it"));

        standing = await StandingAsync(fixture, lambda.PrivateKey);

        Assert.AreEqual("Denied", standing["state"]!.GetValue<string>());
        Assert.AreEqual("Tell me which customers see it", standing["operatorNote"]!.GetValue<string>(), "the agent reads what the operator said");

        var anew = await JsonAsync<LambdaCapabilityResponse>(fixture, $"/api/v1/lambdas/{lambda.PrivateKey}/capabilities/orders/request", HttpMethod.Put,
                                                             new CapabilityRequest("open orders for the owner only, never for customers"));

        Assert.AreEqual("Pending", anew.State, "asked again, it waits anew");
        Assert.IsNull(anew.Note, "and what was said about the last request does not answer this one");

        // room is given allowing, never declining - and a refusal decides nothing
        using (var roomDeclining = await fixture.SendAsOperatorAsync(HttpMethod.Put, $"/api/v1/admin/lambdas/shop/capabilities/{OrdersCapability.Key}",
                                                                     new CapabilityDecision(false, null, 1024 * 1024)))
        {
            Assert.AreEqual(HttpStatusCode.BadRequest, roomDeclining.StatusCode, "room is given allowing, not declining");
        }

        using (var tooLittle = await fixture.SendAsOperatorAsync(HttpMethod.Put, $"/api/v1/admin/lambdas/shop/capabilities/{OrdersCapability.Key}",
                                                                 new CapabilityDecision(true, null, 100)))
        {
            Assert.AreEqual(HttpStatusCode.BadRequest, tooLittle.StatusCode, "less than a block is no room");
        }

        Assert.AreEqual("Pending", (await StandingAsync(fixture, lambda.PrivateKey))["state"]!.GetValue<string>(), "and what was refused decided nothing");

        // allowed: it may be used, once switched on - the code compiles, and is told it is off
        var detail = await DecideAsync(fixture, "shop", new CapabilityDecision(true));

        Assert.AreEqual("Available", detail.Capabilities!.Single(c => c.Id == OrdersCapability.Key).State, "the operator's page says it is allowed and off");

        standing = await StandingAsync(fixture, lambda.PrivateKey);

        Assert.AreEqual("Available", standing["state"]!.GetValue<string>(), "allowed, and off until switched on");
        Assert.IsFalse(standing["on"]!.GetValue<bool>());
        Assert.Contains("enable_capability 'orders'", standing["next"]!.GetValue<string>(), "and the code that uses it is told how");
    }

    /// <summary>
    /// Allowed but off, the code goes online and its calls fail saying why;
    /// switched on, the next request reaches the system - the lambda's and a
    /// preview of a draft's, without anything deployed again.
    /// </summary>
    private static async Task SwitchedOnItIsUsedFromTheNextRequestAsync(LambdaFixture fixture, OrdersCapability orders, LambdaResponse lambda, long id)
    {
        var deployed = await DeployAsync(fixture, lambda.PrivateKey, null);

        Assert.IsTrue(deployed.Success, "allowed, it compiles: " + string.Join("; ", deployed.Diagnostics.Select(d => d.Message)));

        using (var off = await fixture.GetAsync("/", host: $"{lambda.PublicKey}.localhost"))
        {
            Assert.AreEqual(HttpStatusCode.InternalServerError, off.StatusCode, "while it is off, a call of it fails");
        }

        var logs = await ToolAsync(fixture, "read_logs", new JsonObject { ["privateKey"] = lambda.PrivateKey });

        Assert.Contains("enable_capability 'orders'", Said(logs["lines"]!), "and its log says how to switch it on");

        Assert.IsFalse(orders.Calls.Contains($"activate {id}"), "and the system was never asked to keep anything");

        var switched = (await ToolAsync(fixture, "enable_capability", new JsonObject { ["privateKey"] = lambda.PrivateKey, ["capability"] = "orders" }));

        Assert.AreEqual("Active", switched["entry"]!["state"]!.GetValue<string>());
        Assert.IsTrue(switched["entry"]!["on"]!.GetValue<bool>());
        Assert.AreEqual(3, switched["entry"]!["items"]!.GetValue<int>(), "with what the system says it holds");
        Assert.Contains($"activate {id}", orders.Calls, "the system is asked to keep the lambda's before the lambda uses it");

        Assert.AreEqual("3 orders", await ServedAsync(fixture, $"{lambda.PublicKey}.localhost"), "used from the next request, without a deploy");

        // a draft works on its copy, which its preview reaches
        using var created = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{lambda.PrivateKey}/features", new CreateFeatureRequest("Totals"));

        var feature = await created.GetContentAsync<FeatureResponse>();

        Assert.IsTrue(orders.Calls.Any(c => c.StartsWith($"copy {id} {id}/", StringComparison.Ordinal)), "a draft starts with a copy: " + string.Join(", ", orders.Calls));

        var ofTheDraft = await JsonAsync<List<LambdaCapabilityResponse>>(fixture, $"/api/v1/lambdas/{lambda.PrivateKey}/features/{feature.Key}/capabilities");

        Assert.AreEqual("Active", ofTheDraft.Single(c => c.Id == OrdersCapability.Key).State, "the draft may use what the lambda may");
        Assert.IsTrue(ofTheDraft.Single(c => c.Id == OrdersCapability.Key).Uses, "and its code, a copy of the newest version's, uses it");

        using (var preview = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{lambda.PrivateKey}/features/{feature.Key}/preview/start"))
        {
            Assert.AreEqual(HttpStatusCode.OK, preview.StatusCode, await preview.Content.ReadAsStringAsync());
        }

        using (var previewed = await fixture.GetAsync($"/features/{feature.Key}/"))
        {
            Assert.AreEqual("3 orders", await previewed.Content.ReadAsStringAsync(), "and so does its preview");
        }

        using (var deleted = await fixture.SendAsync(HttpMethod.Delete, $"/api/v1/lambdas/{lambda.PrivateKey}/features/{feature.Key}"))
        {
            Assert.IsTrue(deleted.IsSuccessStatusCode, await deleted.Content.ReadAsStringAsync());
        }
    }

    /// <summary>
    /// Taking it away deletes nothing: the lambda stops using it, and what it
    /// kept stays the owner's, who alone switches it off and so deletes it.
    /// </summary>
    private static async Task TakenAwayWhatItKeptIsTheOwnersToDeleteAsync(LambdaFixture fixture, OrdersCapability orders, LambdaResponse lambda, long id)
    {
        await DecideAsync(fixture, "shop", new CapabilityDecision(false, "Moved to the new order system"));

        using (var stopped = await fixture.GetAsync("/", host: $"{lambda.PublicKey}.localhost"))
        {
            Assert.AreNotEqual(HttpStatusCode.OK, stopped.StatusCode, "taken away, the lambda no longer compiles against it");
        }

        Assert.IsFalse(orders.Calls.Any(c => c.StartsWith("deactivate", StringComparison.Ordinal)), "and nothing it kept is deleted");

        var standing = await StandingAsync(fixture, lambda.PrivateKey);

        Assert.AreEqual("Denied", standing["state"]!.GetValue<string>());
        Assert.IsTrue(standing["on"]!.GetValue<bool>(), "what it kept is still there");
        Assert.Contains("owner", standing["next"]!.GetValue<string>(), "and the agent is told it is the owner's");

        var off = await JsonAsync<LambdaCapabilityResponse>(fixture, $"/api/v1/lambdas/{lambda.PrivateKey}/capabilities/orders", HttpMethod.Delete);

        Assert.IsFalse(off.On, "the owner switches off what the lambda may no longer use");
        Assert.AreEqual("Denied", off.State, "which leaves what was decided as it was");
        Assert.Contains($"deactivate {id}", orders.Calls, "and so deletes what it kept");

        using var stateless = await fixture.SendAsync(HttpMethod.Delete, $"/api/v1/lambdas/{lambda.PrivateKey}/capabilities/connectivity");

        Assert.AreEqual(HttpStatusCode.Conflict, stateless.StatusCode, "what keeps nothing has nothing to switch off");
    }

    /// <summary>
    /// A lambda whose tier does not offer it is told which tiers do, and
    /// cannot ask; one whose tier has it switches it on without asking.
    /// </summary>
    private static async Task ATierThatDoesNotOfferItSaysWhichDoesAsync(LambdaFixture fixture)
    {
        var core = await fixture.CreateLambdaAsync("core");

        await fixture.ChangeTierAsync(core.PrivateKey, LambdaTier.System);

        var standing = await StandingAsync(fixture, core.PrivateKey);

        Assert.AreEqual("Unavailable", standing["state"]!.GetValue<string>());
        CollectionAssert.AreEquivalent(new[] { "Sandbox", "Production" }, standing["offeredIn"]!.AsArray().Select(t => t!.GetValue<string>()).ToList(),
                                       "told apart from what no tier has: these may have it or ask for it");

        using (var asked = await fixture.SendAsync(HttpMethod.Put, $"/api/v1/lambdas/{core.PrivateKey}/capabilities/orders/request", new CapabilityRequest("anything")))
        {
            Assert.AreEqual(HttpStatusCode.Forbidden, asked.StatusCode, "what its tier does not offer is not asked for");
            Assert.Contains("Production", await asked.Content.ReadAsStringAsync(), "and the refusal says which tier would have it");
        }

        var shop = await fixture.CreateLambdaAsync("store");

        await fixture.ChangeTierAsync(shop.PrivateKey, LambdaTier.Production);

        Assert.AreEqual("Available", (await StandingAsync(fixture, shop.PrivateKey))["state"]!.GetValue<string>(), "production has it, once switched on");

        var on = await JsonAsync<LambdaCapabilityResponse>(fixture, $"/api/v1/lambdas/{shop.PrivateKey}/capabilities/orders", HttpMethod.Put);

        Assert.AreEqual("Active", on.State, "switched on without asking anybody");
        Assert.AreEqual("Allow", on.Rule);
        Assert.IsNull(on.Status, "nothing was asked or decided");

        var all = await JsonAsync<List<LambdaCapabilityResponse>>(fixture, $"/api/v1/lambdas/{shop.PrivateKey}/capabilities");

        CollectionAssert.AreEqual(new[] { "database", "workspace", "secrets", "connectivity", "orders" }, all.Select(c => c.Id).ToList(),
                                  "the platform's own first, then the host's");
        Assert.AreEqual("Active", all.Single(c => c.Id == "connectivity").State, "production connects");
        Assert.AreEqual("Active", all.Single(c => c.Id == "workspace").State, "and has its workspace from the start");
        Assert.AreEqual("Available", all.Single(c => c.Id == "database").State, "and a database once switched on");
    }

    /// <summary>
    /// What the platform brings is decided like any other: where the operator
    /// lets the sandbox only ask for a database, the guide says so, an agent
    /// switching one on or using it is told to ask, and asking is how it is had.
    /// </summary>
    private static async Task WhatThePlatformBringsIsDecidedAlikeAsync(LambdaFixture fixture)
    {
        await OperatorJsonAsync<AdminCapability>(fixture, "/api/v1/admin/capabilities/database", HttpMethod.Put, new AdminCapabilityRules(new() { ["Sandbox"] = "Ask" }));

        var row = Guide.Section(await Guide.ReadAsync(fixture), "capabilities").Split('\n').Single(l => l.StartsWith("| database |", StringComparison.Ordinal));

        Assert.AreEqual("ask", row.Split('|', StringSplitOptions.TrimEntries)[3], "the guide says a sandbox lambda asks for it: " + row);

        var notes = await fixture.CreateLambdaAsync("notes");

        var enabled = await ToolAsync(fixture, "enable_capability", new JsonObject { ["privateKey"] = notes.PrivateKey, ["capability"] = "Database" }, allowError: true);

        Assert.IsTrue(enabled["isError"]?.GetValue<bool>() ?? false, "a database is not switched on without the operator");
        Assert.Contains("request_capability", Said(enabled), "and the refusal says how to ask");

        var refused = await DeployAsync(fixture, notes.PrivateKey, "return Inline.Create().Get(async () => { await using var connection = await Database.GetConnectionAsync(); return \"kept\"; });");

        Assert.IsTrue(refused.Diagnostics.Any(d => d.Id == "LAMBDA0004" && d.Message.Contains("request_capability 'database'")),
                      "code that uses it does not compile, saying how to ask: " + string.Join("; ", refused.Diagnostics.Select(d => $"{d.Id} {d.Message}")));

        var read = await ToolAsync(fixture, "read_lambda", new JsonObject { ["privateKey"] = notes.PrivateKey });

        Assert.AreEqual("Requestable", read["capabilities"]!["database"]!["state"]!.GetValue<string>(), "read_lambda says it may be asked for");
        Assert.IsTrue(read["capabilities"]!["database"]!["uses"]!.GetValue<bool>(), "and that the newest version uses it");

        var asked = await ToolAsync(fixture, "request_capability", new JsonObject
        {
            ["privateKey"] = notes.PrivateKey,
            ["capability"] = "database",
            ["purpose"] = "to keep the notes people write"
        });

        Assert.AreEqual("Pending", asked["entry"]!["state"]!.GetValue<string>(), "asked, it waits for the operator");

        // allowed with room of its own, which its data is held to from then on
        var allowed = await DecideAsync(fixture, "notes", new CapabilityDecision(true, "Fine, with a little room", 2 * 4096), "database");

        Assert.AreEqual(2 * 4096, allowed.Lambda.DataBytes, "the room it was given is its own");
        Assert.AreEqual("Available", allowed.Capabilities!.Single(c => c.Id == "database").State, "allowed, and off until switched on");

        var summary = await JsonAsync<LambdaSummaryResponse>(fixture, $"/api/v1/lambdas/{notes.PrivateKey}/summary");

        Assert.AreEqual(2 * 4096, summary.Limits.DataBytes, "the owner sees the room it has");

        using (var request = fixture.Host.GetRequest($"/api/v1/lambdas/{notes.PrivateKey}/files/large.bin/content", HttpMethod.Put))
        {
            request.Content = new ByteArrayContent(new byte[3 * 4096]);
            request.Content.Headers.ContentType = new("application/octet-stream");

            using var written = await fixture.Host.GetResponseAsync(request);

            Assert.AreEqual(HttpStatusCode.BadRequest, written.StatusCode, "more than its room is refused");
            Assert.Contains($"{2 * 4096} bytes", await written.Content.ReadAsStringAsync(), "saying how much it has");
        }

        // given its tier's room again
        var tiers = await OperatorJsonAsync<AdminLambdaDetail>(fixture, "/api/v1/admin/lambdas/notes/data-limit", HttpMethod.Put, new DataLimitRequest());

        Assert.IsNull(tiers.Lambda.DataBytes, "back to what its tier gives");

        await OperatorJsonAsync<AdminCapability>(fixture, "/api/v1/admin/capabilities/database", HttpMethod.Put, new AdminCapabilityRules(new() { ["Sandbox"] = "Allow" }));
    }

    /// <summary>
    /// The operator's census counts who has it, and the usage report counts
    /// what the installation adds without naming any of it.
    /// </summary>
    private static async Task WhatIsHadIsCountedWithoutNamingItAsync(LambdaFixture fixture, FakeCollector collector)
    {
        var counted = (await OperatorJsonAsync<List<AdminCapability>>(fixture, "/api/v1/admin/capabilities")).Single(c => c.Id == OrdersCapability.Key).Counted!;

        Assert.AreEqual(1, counted.Granted, "one lambda may use it");
        Assert.AreEqual(1, counted.Active, "and has it switched on");
        Assert.AreEqual(0, counted.Pending);

        await fixture.Platform.Services.GetRequiredService<IUsageReportService>().SendAsync();

        var said = collector.Reports.Last().Body;

        Assert.DoesNotContain(OrdersCapability.Key, said, "the report never names what an installation adds");

        var custom = JsonNode.Parse(said)!["capabilities"]!["custom"]!;

        Assert.AreEqual(1, custom["installed"]!.GetValue<int>(), "it counts that there is one");
        Assert.AreEqual(1, custom["active"]!.GetValue<int>(), "and how many lambdas have one");
    }

    #endregion

    #region Helpers

    private static async Task<AdminLambdaDetail> DecideAsync(LambdaFixture fixture, string publicKey, CapabilityDecision decision, string capability = OrdersCapability.Key)
        => await OperatorJsonAsync<AdminLambdaDetail>(fixture, $"/api/v1/admin/lambdas/{publicKey}/capabilities/{capability}", HttpMethod.Put, decision);

    private static async Task<T> OperatorJsonAsync<T>(LambdaFixture fixture, string path, HttpMethod? method = null, object? body = null)
    {
        using var response = await fixture.SendAsOperatorAsync(method ?? HttpMethod.Get, path, body);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, $"{path}: {await response.Content.ReadAsStringAsync()}");

        return await response.GetContentAsync<T>();
    }

    /// <summary>
    /// What an answer says, as text - JSON as written escapes quotes.
    /// </summary>
    private static string Said(JsonNode node)
        => node.ToJsonString(new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    private static async Task<List<CapabilityResponse>> ListAsync(LambdaFixture fixture)
        => await JsonAsync<List<CapabilityResponse>>(fixture, "/api/v1/capabilities");

    /// <summary>
    /// Where the capability of the tests stands for a lambda, as read_lambda says it.
    /// </summary>
    private static async Task<JsonNode> StandingAsync(LambdaFixture fixture, string privateKey)
    {
        var read = (await ToolAsync(fixture, "read_lambda", new JsonObject { ["privateKey"] = privateKey }));

        return read["capabilities"]![OrdersCapability.Key] ?? throw new AssertFailedException("read_lambda lists the capability: " + read["capabilities"]!.ToJsonString());
    }

    /// <summary>
    /// Calls a tool as an agent of the user's own: its structured answer, or the error.
    /// </summary>
    private static Task<JsonNode> ToolAsync(LambdaFixture fixture, string tool, JsonObject arguments, bool allowError = false)
        => AgentCalls.ToolAsync(fixture, tool, arguments, null, allowError);

    private static async Task<T> JsonAsync<T>(LambdaFixture fixture, string path, HttpMethod? method = null, object? body = null)
    {
        using var response = await fixture.SendAsync(method ?? HttpMethod.Get, path, body);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, $"{path}: {await response.Content.ReadAsStringAsync()}");

        return await response.GetContentAsync<T>();
    }

    /// <summary>
    /// Saves the code, when there is any, and tries to put the newest version online.
    /// </summary>
    private static async Task<DeploymentOutcomeResponse> DeployAsync(LambdaFixture fixture, string privateKey, string? code)
    {
        if (code != null)
        {
            using var saved = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{privateKey}/versions", LambdaFixture.Version(code));

            Assert.AreEqual(HttpStatusCode.Created, saved.StatusCode, await saved.Content.ReadAsStringAsync());
        }

        using var response = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{privateKey}/deployment/start", new DeploymentRequest(null));

        return await response.GetContentAsync<DeploymentOutcomeResponse>();
    }

    private static async Task<string> ServedAsync(LambdaFixture fixture, string host)
    {
        using var response = await fixture.GetAsync("/", host: host);

        var body = await response.Content.ReadAsStringAsync();

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, body);

        return body;
    }

    #endregion

}
