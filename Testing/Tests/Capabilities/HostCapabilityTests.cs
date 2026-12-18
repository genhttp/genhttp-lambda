using System.IO.Compression;
using System.Net;
using System.Text.Json.Nodes;

using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Rest.Model;
using GenHTTP.Lambda.Services.Deployment.Model;
using GenHTTP.Lambda.Tests.Git;
using GenHTTP.Lambda.Tests.Infrastructure;

using GenHTTP.Lambda.Services.UsageReports;

using GenHTTP.Testing;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace GenHTTP.Lambda.Tests.Capabilities;

/// <summary>
/// A capability a host adds - the order system of an organization - which
/// lambdas use only where the operator lets them, and whose data follows a
/// lambda through its drafts and its end.
/// </summary>
[TestClass]
public sealed class HostCapabilityTests
{

    /// <summary>
    /// A lambda that shows the orders of the shop - in an interpolated string,
    /// which is where code names what it shows most often.
    /// </summary>
    private const string Counting = "return Inline.Create().Get(async () => $\"{OrderFormat.Of(await Orders.CountAsync())}\");";

    [TestMethod]
    public async Task AHostsCapabilityServesOnlyTheLambdasTheOperatorLetsUseIt()
    {
        var orders = new OrdersCapability();

        await using var fixture = await LambdaFixture.CreateWithCapabilityAsync(orders);

        var lambda = await fixture.CreateLambdaAsync("shop");

        var id = (await fixture.Lambdas.GetIdAsync(lambda.PrivateKey))!.Value;

        // a capability that says nothing of its tiers is used nowhere until the operator decides
        foreach (var tier in Enum.GetValues<LambdaTier>())
        {
            Assert.AreEqual(CapabilityRule.Deny, fixture.Rules.RuleOf(OrdersCapability.Key, tier), $"denied in the tier {tier} unless the operator says otherwise");
        }

        // denied: the code is saved and refused as it goes online, saying what it would need
        var refused = await DeployAsync(fixture, lambda.PrivateKey, Counting);

        Assert.IsFalse(refused.Success, "code that uses what the lambda may not does not compile");

        var why = refused.Diagnostics.FirstOrDefault(d => d.Id == "LAMBDA0004");

        Assert.IsNotNull(why, "refused as a capability withheld, not as a name nobody knows: " + string.Join("; ", refused.Diagnostics.Select(d => $"{d.Id} {d.Message}")));
        Assert.Contains("'orders'", why.Message, "names the capability");
        Assert.Contains("Orders: the orders of the shop", why.Message, "and says what it is");
        Assert.Contains("which orders the app shows", why.Message, "and what to say asking for it");

        // its namespace as much as its member
        var named = await fixture.Deployments.ValidateAsync(LambdaFixture.Snippet("using Acme.Orders;\n\nreturn Inline.Create();"),
                                                            settings: fixture.Rules.SettingsFor(LambdaTier.Sandbox));

        Assert.IsTrue(named.Diagnostics.Any(d => d.Id == "LAMBDA0004" && d.Message.Contains("'Acme.Orders'")),
                      "a namespace of the capability is withheld with it: " + string.Join("; ", named.Diagnostics.Select(d => $"{d.Id} {d.Message}")));

        await APushIsCheckedAgainstWhatTheLambdaMayUseAsync(fixture, lambda);

        await WhatComesSwitchedOnIsNotHadWhereItIsDeniedAsync(fixture, orders, lambda, id);

        Assert.IsEmpty(await CompletedAsync(fixture, lambda.PrivateKey), "the editor offers nothing of what the lambda may not use");

        // allowed in its tier: the same version compiles, bound to the system
        await fixture.Rules.SaveAsync(OrdersCapability.Key, new Dictionary<LambdaTier, CapabilityRule> { [LambdaTier.Sandbox] = CapabilityRule.Allow });

        var deployed = await DeployAsync(fixture, lambda.PrivateKey, null);

        Assert.IsTrue(deployed.Success, "compiles once it may: " + string.Join("; ", deployed.Diagnostics.Select(d => d.Message)));

        Assert.AreEqual("3 orders", await ServedAsync(fixture, lambda.PublicKey), "the lambda reaches the system through the member it was handed");

        Assert.Contains("CountAsync", await CompletedAsync(fixture, lambda.PrivateKey), "and the editor completes it, as the code compiles");

        orders.Count = 5;

        Assert.AreEqual("5 orders", await ServedAsync(fixture, lambda.PublicKey), "and asks it as it is now");

        await WhatItsSurfaceDoesNotOfferIsRefusedAsync(fixture);

        await ADraftWorksOnACopyAsync(fixture, orders, lambda, id);

        await AnExportCarriesWhatTheCodeUsesAsync(fixture, lambda);

        // taken away: the lambda is compiled without it as it is next asked
        // for, and nothing of what the system keeps for it is deleted
        await fixture.Rules.SaveAsync(OrdersCapability.Key, new Dictionary<LambdaTier, CapabilityRule> { [LambdaTier.Sandbox] = CapabilityRule.Deny });

        using (var withdrawn = await fixture.GetAsync("/", host: $"{lambda.PublicKey}.localhost"))
        {
            Assert.AreNotEqual(HttpStatusCode.OK, withdrawn.StatusCode, "a lambda no longer let use it does not reach the system any more");
        }

        Assert.IsFalse(orders.Calls.Any(c => c.StartsWith("deactivate") || c.StartsWith("delete all")), "taking it away deletes nothing: " + string.Join(", ", orders.Calls));

        var kept = await StoreAsync(fixture, lambda.PrivateKey);

        Assert.IsTrue(kept.Enabled, "what it had as it came stays switched on, its owner's to delete");
        Assert.AreEqual(5, kept.Items, "counted as the system counts it");

        // gone: what the system kept for the lambda goes with it
        using (var deleted = await fixture.SendAsync(HttpMethod.Delete, $"/api/v1/lambdas/{lambda.PrivateKey}"))
        {
            Assert.IsTrue(deleted.IsSuccessStatusCode, await deleted.Content.ReadAsStringAsync());
        }

        Assert.Contains($"delete all {id}", orders.Calls, "a lambda that is deleted takes what it kept with it");
    }

    /// <summary>
    /// A host that no longer installs a capability leaves what was decided and
    /// kept of it in the records: no door fails on it, none names it, and the
    /// usage report does not count it.
    /// </summary>
    [TestMethod]
    public async Task ACapabilityTheHostNoLongerHasIsLeftAloneThroughEveryDoor()
    {
        var directory = Path.Combine(Path.GetTempPath(), "genhttp-lambda-tests", Guid.NewGuid().ToString("n"));

        string asking, having;

        var orders = new OrdersCapability(enabledByDefault: false);

        await using (var first = await LambdaFixture.CreateWithCapabilityAsync(orders, o => LambdaFixture.WithPanel(o) with { DataDirectory = directory }))
        {
            await SucceedsAsync(await first.SendAsOperatorAsync(HttpMethod.Put, "/api/v1/admin/capabilities/orders", new AdminCapabilityRules(new() { ["Sandbox"] = "Ask" })));

            asking = (await first.CreateLambdaAsync("asking")).PrivateKey;
            having = (await first.CreateLambdaAsync("having")).PrivateKey;

            await SucceedsAsync(await first.SendAsync(HttpMethod.Put, $"/api/v1/lambdas/{asking}/capabilities/orders/request", new CapabilityRequest("the open orders")));
            await SucceedsAsync(await first.SendAsOperatorAsync(HttpMethod.Put, "/api/v1/admin/lambdas/having/capabilities/orders", new CapabilityDecision(true)));
            await SucceedsAsync(await first.SendAsync(HttpMethod.Put, $"/api/v1/lambdas/{having}/capabilities/orders"));

            await first.DeployAsync(having, Counting);

            Assert.AreEqual("3 orders", await ServedAsync(first, "having"), "bound to the system while the platform runs");
        }

        Assert.IsTrue(orders.Calls.Any(c => c.StartsWith("sever ", StringComparison.Ordinal)),
                      "what the lambda was handed of the host's is severed as its platform is gone: " + string.Join(", ", orders.Calls));

        SqliteConnection.ClearAllPools();

        await using var collector = FakeCollector.Start();

        await using var fixture = await LambdaFixture.CreateAsync(o => LambdaFixture.WithPanel(o) with { DataDirectory = directory, UsageReportUrl = collector.Url });

        // the operator's doors
        Assert.DoesNotContain("orders", await ReadAsync(fixture, "/api/v1/admin/capabilities", asOperator: true), "not listed among what is installed");
        Assert.DoesNotContain("orders", await ReadAsync(fixture, "/api/v1/admin/capabilities/requests", asOperator: true), "nor among the requests");
        Assert.DoesNotContain("\"requestsWaiting\":1", await ReadAsync(fixture, "/api/v1/admin/overview", asOperator: true), "nor waiting on the dashboard");
        Assert.DoesNotContain("orders", await ReadAsync(fixture, "/api/v1/admin/lambdas", asOperator: true), "nor marked in the list");
        Assert.Contains("\"matched\":0", await ReadAsync(fixture, "/api/v1/admin/lambdas?uses=requested", asOperator: true), "nor found asking for something");

        foreach (var key in new[] { "asking", "having" })
        {
            Assert.DoesNotContain("\"orders\"", await ReadAsync(fixture, $"/api/v1/admin/lambdas/{key}", asOperator: true), $"nor on the page of {key}");
        }

        using (var decided = await fixture.SendAsOperatorAsync(HttpMethod.Put, "/api/v1/admin/lambdas/asking/capabilities/orders", new CapabilityDecision(true)))
        {
            Assert.AreEqual(HttpStatusCode.NotFound, decided.StatusCode, "and there is nothing to decide");
        }

        // the owner's
        foreach (var key in new[] { asking, having })
        {
            Assert.DoesNotContain("\"orders\"", await ReadAsync(fixture, $"/api/v1/lambdas/{key}/capabilities"), "the owner is not offered it");
            await ReadAsync(fixture, $"/api/v1/lambdas/{key}/summary");
            await ReadAsync(fixture, $"/api/v1/lambdas/{key}/export");
        }

        using (var served = await fixture.GetAsync("/", host: "having.localhost"))
        {
            Assert.AreNotEqual(HttpStatusCode.OK, served.StatusCode, "code that uses what is not there does not compile");
        }

        // and the report
        await fixture.Platform.Services.GetRequiredService<IUsageReportService>().SendAsync();

        var report = collector.Reports.Last().Body;

        Assert.AreEqual(0, JsonNode.Parse(report)!["capabilities"]!["custom"]!["installed"]!.GetValue<int>(), "the report counts what is installed");
    }

    /// <summary>
    /// A capability lambdas reach through no member of their own - a library
    /// the host hands them - is used where the code names one of its types,
    /// though it never writes its namespace: said so to the owner, and
    /// carried by the export, which builds on its own. A comment naming it is
    /// not a use.
    /// </summary>
    [TestMethod]
    public async Task ACapabilityTheCodeReachesOnlyThroughItsTypesTravelsWithTheProject()
    {
        await using var fixture = await LambdaFixture.CreateWithCapabilityAsync(new OrdersCapability(bound: false));

        await fixture.Rules.SaveAsync(OrdersCapability.Key, new Dictionary<LambdaTier, CapabilityRule> { [LambdaTier.Sandbox] = CapabilityRule.Allow });

        var lambda = await fixture.CreateLambdaAsync("formats");

        // the version a comment names it in
        var mentioned = await DeployAsync(fixture, lambda.PrivateKey, "// OrderFormat says how many orders there are, elsewhere\nreturn Inline.Create().Get(() => \"none\");");

        Assert.IsTrue(mentioned.Success, string.Join("; ", mentioned.Diagnostics.Select(d => d.Message)));

        Assert.IsFalse(await UsesAsync(fixture, lambda.PrivateKey), "a comment naming one of its types is no use of it");

        Assert.IsFalse((await ExportAsync(fixture, lambda)).Any(e => e.EndsWith("/OrderFormat.cs", StringComparison.Ordinal)), "nor carried by the project");

        // the version that uses it, through the namespace every file imports
        var used = await DeployAsync(fixture, lambda.PrivateKey, "return Inline.Create().Get(() => $\"{OrderFormat.Of(3)}\");");

        Assert.IsTrue(used.Success, string.Join("; ", used.Diagnostics.Select(d => d.Message)));

        Assert.AreEqual("3 orders", await ServedAsync(fixture, lambda.PublicKey));

        Assert.IsTrue(await UsesAsync(fixture, lambda.PrivateKey), "a type of its own named by itself is a use of it");

        var directory = Path.Combine(Path.GetTempPath(), "genhttp-lambda-tests", $"export-{Guid.NewGuid():n}");

        var names = await ExportAsync(fixture, lambda, directory);

        Assert.Contains($"{lambda.PublicKey}/Platform/Capabilities/Orders/OrderFormat.cs", names, "the project carries the library");

        var usings = await File.ReadAllTextAsync(Path.Combine(directory, lambda.PublicKey, "Platform", "Usings.cs"));

        Assert.Contains("global using Acme.Orders.Formatting;", usings, "and imports its namespace, as the platform did");

        var (_, exit, said) = await ProjectBuild.RunAsync(lambda.PublicKey, Path.Combine(directory, lambda.PublicKey));

        Assert.AreEqual(0, exit, "the project builds on its own: " + said);
        Assert.IsEmpty(ProjectBuild.Warnings(said), "without a warning of the compiler's: " + string.Join("\n", ProjectBuild.Warnings(said)));
    }

    #region Scenarios

    /// <summary>
    /// A clone of the lambda carries the capability, so code can be written
    /// against it; the push is what refuses it while the lambda may not use it.
    /// </summary>
    private static async Task APushIsCheckedAgainstWhatTheLambdaMayUseAsync(LambdaFixture fixture, LambdaResponse lambda)
    {
        using var git = new GitClient();

        await git.CloneAsync(fixture.EditorUrl(lambda), "shop");

        Assert.Contains("interface IOrders", git.Read("shop", "Platform/Capabilities/Orders/IOrders.cs"), "a clone carries every capability installed");

        git.Write("shop", "Project.cs", PushTests.ProjectOf("var pushed = true;\n" + Counting));

        await git.CommitAsync("shop", "Counts the orders");

        var pushed = await git.TryAsync("shop", "push");

        Assert.AreNotEqual(0, pushed.ExitCode, "a push that uses what the lambda may not is refused");
        Assert.Contains("'orders'", pushed.Said, "saying which capability it would need");
    }

    /// <summary>
    /// One that comes switched on is not had by a lambda that may not use it:
    /// not listed as on, not counted, and not copied for its drafts.
    /// </summary>
    private static async Task WhatComesSwitchedOnIsNotHadWhereItIsDeniedAsync(LambdaFixture fixture, OrdersCapability orders, LambdaResponse lambda, long id)
    {
        var store = await StoreAsync(fixture, lambda.PrivateKey);

        Assert.IsFalse(store.Enabled, "a lambda that may not use it does not have it, however it comes");
        Assert.AreEqual(0, store.Items, "and holds nothing of it");
        Assert.IsFalse(orders.Calls.Any(c => c.StartsWith("usage ", StringComparison.Ordinal)),
                       "nor is the system asked what it keeps for a lambda that may not use it: " + string.Join(", ", orders.Calls));

        using (var created = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{lambda.PrivateKey}/features", new CreateFeatureRequest("Not yet")))
        {
            Assert.AreEqual(HttpStatusCode.Created, created.StatusCode, await created.Content.ReadAsStringAsync());

            var feature = await created.GetContentAsync<FeatureResponse>();

            using var deleted = await fixture.SendAsync(HttpMethod.Delete, $"/api/v1/lambdas/{lambda.PrivateKey}/features/{feature.Key}");

            Assert.IsTrue(deleted.IsSuccessStatusCode, await deleted.Content.ReadAsStringAsync());
        }

        Assert.IsFalse(orders.Calls.Any(c => c.StartsWith($"copy {id}", StringComparison.Ordinal)),
                       "its draft gets no copy of it: " + string.Join(", ", orders.Calls));
    }

    /// <summary>
    /// A draft gets a copy of what the system keeps for the lambda, and the
    /// copy goes with the draft.
    /// </summary>
    private static async Task ADraftWorksOnACopyAsync(LambdaFixture fixture, OrdersCapability orders, LambdaResponse lambda, long id)
    {
        using var created = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{lambda.PrivateKey}/features", new CreateFeatureRequest("Bigger list"));

        Assert.AreEqual(HttpStatusCode.Created, created.StatusCode, await created.Content.ReadAsStringAsync());

        var feature = await created.GetContentAsync<FeatureResponse>();

        var copy = orders.Calls.SingleOrDefault(c => c.StartsWith($"copy {id} {id}/", StringComparison.Ordinal));

        Assert.IsNotNull(copy, "a draft starts with a copy of the lambda's data: " + string.Join(", ", orders.Calls));

        using (var deleted = await fixture.SendAsync(HttpMethod.Delete, $"/api/v1/lambdas/{lambda.PrivateKey}/features/{feature.Key}"))
        {
            Assert.IsTrue(deleted.IsSuccessStatusCode, await deleted.Content.ReadAsStringAsync());
        }

        Assert.Contains($"delete {copy.Split(' ')[2]}", orders.Calls, "and its copy goes with it");
    }

    /// <summary>
    /// The download of the lambda carries the contract and the stand-in the
    /// capability ships, and the member the code names.
    /// </summary>
    private static async Task AnExportCarriesWhatTheCodeUsesAsync(LambdaFixture fixture, LambdaResponse lambda)
    {
        using var answer = await fixture.GetAsync($"/api/v1/lambdas/{lambda.PrivateKey}/export");

        Assert.AreEqual(HttpStatusCode.OK, answer.StatusCode);

        using var archive = new ZipArchive(new MemoryStream(await answer.Content.ReadAsByteArrayAsync()));

        var root = lambda.PublicKey;

        var names = archive.Entries.Select(e => e.FullName).ToList();

        Assert.Contains($"{root}/Platform/Capabilities/Orders/IOrders.cs", names, "the contract, which has no package to restore");
        Assert.Contains($"{root}/Platform/Capabilities/Orders/LocalOrders.cs", names, "and what implements it there");
        Assert.DoesNotContain($"{root}/Platform/Capabilities/LocalDatabase.cs", names, "and nothing the code does not use");

        using var reader = new StreamReader(archive.GetEntry($"{root}/Platform/LambdaEnvironment.cs")!.Open());

        var environment = await reader.ReadToEndAsync();

        Assert.Contains("public static readonly global::Acme.Orders.IOrders Orders = new LocalOrders();", environment, "the member is what the capability says");
        Assert.Contains("public static global::Acme.Orders.IOrders Orders => LambdaEnvironment.Orders;", environment, "and every file names it as on the platform");

        using var usings = new StreamReader(archive.GetEntry($"{root}/Platform/Usings.cs")!.Open());

        Assert.Contains("global using Acme.Orders;", await usings.ReadToEndAsync(), "with its namespaces imported, as the platform did");
    }

    #endregion

    #region Helpers

    /// <summary>
    /// What the editor offers after the member of the capability of the tests.
    /// </summary>
    private static async Task<List<string>> CompletedAsync(LambdaFixture fixture, string privateKey)
    {
        const string Code = "var count = Orders.";

        using var response = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{privateKey}/code/completions",
                                                     new CodeRequest([new LambdaFile(LambdaSource.EntryName, Code)], null, 0, Code.Length));

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync());

        return [.. (await response.GetContentAsync<CompletionsResponse>()).Completions.Select(c => c.Label)];
    }

    /// <summary>
    /// Whether the newest version uses the capability of the tests, as its owner is told.
    /// </summary>
    private static async Task<bool> UsesAsync(LambdaFixture fixture, string privateKey)
        => JsonNode.Parse(await ReadAsync(fixture, $"/api/v1/lambdas/{privateKey}/capabilities"))!.AsArray()
                   .Single(c => c!["id"]!.GetValue<string>() == OrdersCapability.Key)!["uses"]!.GetValue<bool>();

    /// <summary>
    /// The files of the lambda's download, written out where a directory is given.
    /// </summary>
    private static async Task<List<string>> ExportAsync(LambdaFixture fixture, LambdaResponse lambda, string? directory = null)
    {
        using var answer = await fixture.GetAsync($"/api/v1/lambdas/{lambda.PrivateKey}/export");

        Assert.AreEqual(HttpStatusCode.OK, answer.StatusCode);

        using var archive = new ZipArchive(new MemoryStream(await answer.Content.ReadAsByteArrayAsync()));

        if (directory != null)
        {
            archive.ExtractToDirectory(directory);
        }

        return [.. archive.Entries.Select(e => e.FullName)];
    }

    private static async Task<DataStoreResponse> StoreAsync(LambdaFixture fixture, string privateKey)
    {
        using var response = await fixture.GetAsync($"/api/v1/lambdas/{privateKey}/data/{OrdersCapability.Key}");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync());

        return await response.GetContentAsync<DataStoreResponse>();
    }

    private static async Task SucceedsAsync(HttpResponseMessage response)
    {
        using (response)
        {
            Assert.IsTrue(response.IsSuccessStatusCode, $"{response.RequestMessage?.RequestUri}: {await response.Content.ReadAsStringAsync()}");
        }
    }

    /// <summary>
    /// What a door answers, which must be an answer rather than a failure.
    /// </summary>
    private static async Task<string> ReadAsync(LambdaFixture fixture, string path, bool asOperator = false)
    {
        using var response = asOperator ? await fixture.GetAsOperatorAsync(path) : await fixture.GetAsync(path);

        var said = await response.Content.ReadAsStringAsync();

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, $"{path}: {said}");

        return said;
    }

    /// <summary>
    /// A lambda that may use a capability uses what its surface offers of its
    /// assemblies, and nothing else of them.
    /// </summary>
    private static async Task WhatItsSurfaceDoesNotOfferIsRefusedAsync(LambdaFixture fixture)
    {
        var settings = fixture.Rules.SettingsFor(LambdaTier.Sandbox);

        var offered = await fixture.Deployments.ValidateAsync(LambdaFixture.Snippet("return Inline.Create().Get(() => OrderFormat.Of(2));"), settings: settings);

        Assert.IsTrue(offered.Success, "what the surface offers compiles: " + Said(offered));

        // the ledger is in the same assembly, which the surface does not offer
        var ledger = await fixture.Deployments.ValidateAsync(LambdaFixture.Snippet("return Inline.Create().Get(() => Acme.Orders.Ledger.Books.Total);"), settings: settings);

        var unoffered = ledger.Diagnostics.FirstOrDefault(d => d.Id == "LAMBDA0004");

        Assert.IsNotNull(unoffered, "what the surface does not offer is refused as the capability's: " + Said(ledger));
        Assert.Contains("is not among what the capability 'orders'", unoffered.Message, "saying the capability does not offer it");
        Assert.AreEqual(1, unoffered.Line, "where it was written");

        // a member it refuses, of a type it offers
        var raw = await fixture.Deployments.ValidateAsync(LambdaFixture.Snippet("return Inline.Create().Get(() => OrderFormat.Raw(2));"), settings: settings);

        Assert.IsTrue(raw.Diagnostics.Any(d => d.Id == "LAMBDA0004" && d.Message.Contains("even one that may use the capability 'orders'")),
                      "a member the surface refuses is refused where the capability may be used: " + Said(raw));

        // and the platform's own policy holds inside it all the same
        var host = await fixture.Deployments.ValidateAsync(LambdaFixture.Snippet("return Inline.Create().Get(() => OrderFormat.Of(System.IO.File.ReadAllText(\"/etc/hostname\").Length));"),
                                                           settings: settings);

        Assert.IsTrue(host.Diagnostics.Any(d => d.Id == "LAMBDA0001"), "a capability does not allow what the platform refuses: " + Said(host));

        static string Said(CompilationOutcome outcome) => string.Join("; ", outcome.Diagnostics.Select(d => $"{d.Id} {d.Line}:{d.Column} {d.Message}"));
    }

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

    private static async Task<string> ServedAsync(LambdaFixture fixture, string publicKey)
    {
        using var response = await fixture.GetAsync("/", host: $"{publicKey}.localhost");

        var body = await response.Content.ReadAsStringAsync();

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, body);

        return body;
    }

    #endregion

}
