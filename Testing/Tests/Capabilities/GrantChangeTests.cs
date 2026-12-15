using System.Net;
using System.Text;
using System.Text.Json.Nodes;

using GenHTTP.Lambda.Rest.Model;
using GenHTTP.Lambda.Tests.Infrastructure;

using GenHTTP.Testing;

namespace GenHTTP.Lambda.Tests.Capabilities;

/// <summary>
/// What a lambda may use changes under it - a rule of its tier, a move to
/// another tier, the operator's decision - and what it had stays its owner's:
/// what it had as it came is kept switched on, readable and deletable but not
/// written to, a lambda that never had it is not counted as having it, and a
/// rule that comes to allow what somebody asked for answers them.
/// </summary>
[TestClass]
public sealed class GrantChangeTests
{

    private const string Reading = "return Inline.Create().Get(async () => await Workspace.ReadTextAsync(\"notes.txt\"));";

    [TestMethod]
    public async Task WhatAGrantTakesAwayIsKeptAndWhatItGivesAnswersWhoAsked()
    {
        await using var fixture = await LambdaFixture.CreateAsync(LambdaFixture.WithPanel);

        await KeptWhereItsTierNoLongerAllowsItAsync(fixture);

        await fixture.DeleteEveryLambdaAsync();

        await KeptWhereItMovesToATierWithoutItAsync(fixture);

        await KeptWhereTheOperatorTakesItBackAsync(fixture);

        await ARuleThatComesToAllowItAnswersWhoAskedAsync(fixture);

        await ACopyOfADemoStartsAsItsTierAllowsAsync(fixture);
    }

    #region Scenarios

    /// <summary>
    /// The workspace every lambda has as it comes is taken from the sandbox:
    /// a lambda that wrote to it keeps it switched on, reads and deletes what
    /// it holds, writes nothing new, and its draft copies none of it; one made
    /// afterwards has none, and none is counted. Allowed again, the one made
    /// afterwards has it as it came, and the one whose owner switched it off
    /// stays without.
    /// </summary>
    private static async Task KeptWhereItsTierNoLongerAllowsItAsync(LambdaFixture fixture)
    {
        var kept = await fixture.CreateLambdaAsync("kept");

        await fixture.DeployAsync(kept.PrivateKey, Reading);

        await UploadAsync(fixture, kept.PrivateKey, "notes.txt", "hello", HttpStatusCode.OK);

        await RulesAsync(fixture, "workspace", "Sandbox", "Deny");

        var workspace = await StoreAsync(fixture, kept.PrivateKey, "workspace");

        Assert.IsTrue(workspace.Enabled, "what it had as it came stays switched on");
        Assert.AreEqual(1, workspace.Items, "with what it holds");
        Assert.IsNull(workspace.Changed, "as it came: nobody switched it");

        Assert.AreEqual("hello", await DownloadAsync(fixture, kept.PrivateKey, "notes.txt"), "its owner still reads it");

        var refused = await UploadAsync(fixture, kept.PrivateKey, "more.txt", "more", HttpStatusCode.Forbidden);

        Assert.Contains("may not use 'workspace' now", refused, "nothing new is written into it, saying why");
        Assert.Contains("can still be read, exported and deleted", refused, "and what is still the owner's");

        using (var folder = await fixture.SendAsync(HttpMethod.Put, $"/api/v1/lambdas/{kept.PrivateKey}/folders/later"))
        {
            Assert.AreEqual(HttpStatusCode.Forbidden, folder.StatusCode, "nor a folder made");
        }

        var standing = await StandingAsync(fixture, kept.PrivateKey, "workspace");

        Assert.AreEqual("Unavailable", standing["state"]!.GetValue<string>(), "its tier does not offer it any more");
        Assert.IsTrue(standing["on"]!.GetValue<bool>(), "and it is still on, holding data from before");

        var census = await CountedAsync(fixture, "workspace");

        Assert.AreEqual(0, census["granted"]!.GetValue<int>(), "no lambda may use it");
        Assert.AreEqual(1, census["kept"]!.GetValue<int>(), "one keeps what it had");

        // one that never had it
        var later = await fixture.CreateLambdaAsync("later");

        Assert.IsFalse((await StoreAsync(fixture, later.PrivateKey, "workspace")).Enabled, "a lambda made now has no workspace");

        var summary = await JsonAsync(fixture, $"/api/v1/lambdas/{later.PrivateKey}/summary");

        Assert.IsFalse(summary["storage"]!["workspaceEnabled"]!.GetValue<bool>(), "and its editor shows none");

        Assert.AreEqual(1, (await CountedAsync(fixture, "workspace"))["kept"]!.GetValue<int>(), "nor is it counted as keeping one");

        CollectionAssert.AreEqual(new[] { "kept" }, await ListedAsync(fixture, "uses=workspace"), "the panel lists only the lambda that keeps one");

        var overview = await OperatorJsonAsync(fixture, "/api/v1/admin/overview");

        Assert.AreEqual(1, overview["lambdas"]!["uses"]!["workspace"]!.GetValue<int>(), "and counts it so");

        // a draft is built with what the lambda may use, so it copies none of it
        var draft = await CreateDraftAsync(fixture, kept.PrivateKey);

        var copied = await JsonAsync(fixture, $"/api/v1/lambdas/{kept.PrivateKey}/features/{draft}/workspace");

        Assert.IsEmpty(copied["files"]!.AsArray(), "a draft gets no copy of what the lambda may no longer use");

        // deleted and switched off by its owner, as anything it keeps
        using (var deleted = await fixture.SendAsync(HttpMethod.Delete, $"/api/v1/lambdas/{kept.PrivateKey}/files/notes.txt"))
        {
            Assert.IsTrue(deleted.IsSuccessStatusCode, "its owner deletes a file: " + await deleted.Content.ReadAsStringAsync());
        }

        using (var off = await fixture.SendAsync(HttpMethod.Delete, $"/api/v1/lambdas/{kept.PrivateKey}/capabilities/workspace"))
        {
            Assert.IsTrue(off.IsSuccessStatusCode, "and switches it off: " + await off.Content.ReadAsStringAsync());
        }

        Assert.IsFalse((await StoreAsync(fixture, kept.PrivateKey, "workspace")).Enabled, "off, and gone");

        // allowed again
        await RulesAsync(fixture, "workspace", "Sandbox", "Allow");

        var given = await StoreAsync(fixture, later.PrivateKey, "workspace");

        Assert.IsTrue(given.Enabled, "the one that never had it has it now, as it comes");
        Assert.IsNull(given.Changed, "nobody switched it");

        Assert.IsFalse((await StoreAsync(fixture, kept.PrivateKey, "workspace")).Enabled, "what its owner switched off stays off");
    }

    /// <summary>
    /// Moved to a tier that does not allow it, a lambda keeps what it had;
    /// moved back, it writes again.
    /// </summary>
    private static async Task KeptWhereItMovesToATierWithoutItAsync(LambdaFixture fixture)
    {
        await RulesAsync(fixture, "workspace", "Production", "Deny");

        var moved = await fixture.CreateLambdaAsync("moved");

        await UploadAsync(fixture, moved.PrivateKey, "notes.txt", "hello", HttpStatusCode.OK);

        await TierAsync(fixture, "moved", "Production");

        var workspace = await StoreAsync(fixture, moved.PrivateKey, "workspace");

        Assert.IsTrue(workspace.Enabled, "moved where it may not have one, it keeps what it had");
        Assert.AreEqual(1, workspace.Items);
        Assert.IsNull(workspace.Changed, "still as it came");

        await UploadAsync(fixture, moved.PrivateKey, "more.txt", "more", HttpStatusCode.Forbidden);

        await TierAsync(fixture, "moved", "Sandbox");

        await UploadAsync(fixture, moved.PrivateKey, "more.txt", "more", HttpStatusCode.OK);

        Assert.AreEqual(2, (await StoreAsync(fixture, moved.PrivateKey, "workspace")).Items, "moved back, it writes again");

        await RulesAsync(fixture, "workspace", "Production", "Allow");
    }

    /// <summary>
    /// The operator takes back what the tier allows of a single lambda: it
    /// keeps what it had, and is told who decided what as it writes.
    /// </summary>
    private static async Task KeptWhereTheOperatorTakesItBackAsync(LambdaFixture fixture)
    {
        var declined = await fixture.CreateLambdaAsync("declined");

        await UploadAsync(fixture, declined.PrivateKey, "notes.txt", "hello", HttpStatusCode.OK);

        await DecideAsync(fixture, "declined", "workspace", new CapabilityDecision(false, "No uploads here, please"));

        Assert.IsTrue((await StoreAsync(fixture, declined.PrivateKey, "workspace")).Enabled, "declined, it keeps what it had");

        var refused = await UploadAsync(fixture, declined.PrivateKey, "more.txt", "more", HttpStatusCode.Forbidden);

        Assert.Contains("No uploads here, please", refused, "the operator's note is what it is told");

        var standing = await StandingAsync(fixture, declined.PrivateKey, "workspace");

        Assert.AreEqual("Denied", standing["state"]!.GetValue<string>());
        Assert.IsTrue(standing["on"]!.GetValue<bool>(), "and still on");

        await DecideAsync(fixture, "declined", "workspace", new CapabilityDecision(true, null));

        await UploadAsync(fixture, declined.PrivateKey, "more.txt", "more", HttpStatusCode.OK);
    }

    /// <summary>
    /// Asked for in tiers that ask, a capability the operator comes to allow
    /// in one of them is no longer waited for there - and still is in the
    /// other. A rule saved again that allowed it before answers nothing: who
    /// asks again after a decline asks the operator.
    /// </summary>
    private static async Task ARuleThatComesToAllowItAnswersWhoAskedAsync(LambdaFixture fixture)
    {
        await RulesAsync(fixture, "database", "Sandbox", "Ask");
        await RulesAsync(fixture, "database", "Production", "Ask");

        var sandbox = await fixture.CreateLambdaAsync("asks-sandbox");
        var production = await fixture.CreateLambdaAsync("asks-production");

        await TierAsync(fixture, "asks-production", "Production");

        foreach (var lambda in new[] { sandbox, production })
        {
            var asked = await JsonAsync(fixture, $"/api/v1/lambdas/{lambda.PrivateKey}/capabilities/database/request", HttpMethod.Put,
                                        new CapabilityRequest("to keep the notes people write"));

            Assert.AreEqual("Pending", asked["state"]!.GetValue<string>(), $"{lambda.PublicKey} waits for the operator");
        }

        await RulesAsync(fixture, "database", "Sandbox", "Allow");

        Assert.AreEqual("Available", (await StandingAsync(fixture, sandbox.PrivateKey, "database"))["state"]!.GetValue<string>(),
                        "allowed in its tier, it waits for nothing and may be switched on");

        Assert.AreEqual("Pending", (await StandingAsync(fixture, production.PrivateKey, "database"))["state"]!.GetValue<string>(),
                        "its tier still asks, so it still waits");

        CollectionAssert.AreEqual(new[] { "asks-production" }, await WaitingAsync(fixture, "database"), "the operator sees only who still waits");

        using (var enabled = await fixture.SendAsync(HttpMethod.Put, $"/api/v1/lambdas/{sandbox.PrivateKey}/capabilities/database"))
        {
            Assert.AreEqual(HttpStatusCode.OK, enabled.StatusCode, "and is switched on: " + await enabled.Content.ReadAsStringAsync());
        }

        // declined in a tier that allows it, asked again: the operator answers that
        await DecideAsync(fixture, "asks-sandbox", "database", new CapabilityDecision(false, "Not for this one"));

        await JsonAsync(fixture, $"/api/v1/lambdas/{sandbox.PrivateKey}/capabilities/database/request", HttpMethod.Put, new CapabilityRequest("it needs to keep notes"));

        await RulesAsync(fixture, "database", "Sandbox", "Allow");

        Assert.AreEqual("Pending", (await StandingAsync(fixture, sandbox.PrivateKey, "database"))["state"]!.GetValue<string>(),
                        "a rule that allowed it already answers nothing");

        // a lambda moved into a tier that allows it waits for nothing either
        await TierAsync(fixture, "asks-production", "Sandbox");

        Assert.AreEqual("Available", (await StandingAsync(fixture, production.PrivateKey, "database"))["state"]!.GetValue<string>(),
                        "moved where it is allowed, it waits for nothing");

        CollectionAssert.AreEqual(new[] { "asks-sandbox" }, await WaitingAsync(fixture, "database"));

        await RulesAsync(fixture, "database", "Production", "Allow");
    }

    /// <summary>
    /// A demo that keeps its records in a database is not copied where a new
    /// lambda may not have one, is copied without it where one has to be
    /// asked for, and with it where it may.
    /// </summary>
    private static async Task ACopyOfADemoStartsAsItsTierAllowsAsync(LambdaFixture fixture)
    {
        await RulesAsync(fixture, "database", "Sandbox", "Deny");

        using (var refused = await fixture.SendAsync(HttpMethod.Post, "/api/v1/lambdas", new CreateLambdaRequest("crud-denied", true, "demo-crud")))
        {
            var said = await refused.Content.ReadAsStringAsync();

            Assert.AreEqual(HttpStatusCode.Forbidden, refused.StatusCode, said);
            Assert.Contains("keeps its records in a database", JsonNode.Parse(said)!["message"]!.GetValue<string>(), "saying why");
        }

        await RulesAsync(fixture, "database", "Sandbox", "Ask");

        var asking = await fixture.CreateLambdaAsync("crud-asking", "demo-crud");

        Assert.IsFalse((await StoreAsync(fixture, asking.PrivateKey, "database")).Enabled, "where it is asked for, the copy starts without it");
        Assert.AreEqual("Requestable", (await StandingAsync(fixture, asking.PrivateKey, "database"))["state"]!.GetValue<string>(), "and may ask");

        await RulesAsync(fixture, "database", "Sandbox", "Allow");

        var allowed = await fixture.CreateLambdaAsync("crud-allowed", "demo-crud");

        Assert.IsTrue((await StoreAsync(fixture, allowed.PrivateKey, "database")).Enabled, "where it may, the copy starts with its database");
    }

    #endregion

    #region Helpers

    private static async Task RulesAsync(LambdaFixture fixture, string capability, string tier, string rule)
        => await OperatorJsonAsync(fixture, $"/api/v1/admin/capabilities/{capability}", HttpMethod.Put, new AdminCapabilityRules(new() { [tier] = rule }));

    private static async Task TierAsync(LambdaFixture fixture, string publicKey, string tier)
        => await OperatorJsonAsync(fixture, $"/api/v1/admin/lambdas/{publicKey}/tier", HttpMethod.Put, new TierRequest(tier));

    private static async Task DecideAsync(LambdaFixture fixture, string publicKey, string capability, CapabilityDecision decision)
        => await OperatorJsonAsync(fixture, $"/api/v1/admin/lambdas/{publicKey}/capabilities/{capability}", HttpMethod.Put, decision);

    /// <summary>
    /// Writes a file into the workspace as its owner would, expecting the status given.
    /// </summary>
    /// <returns>What the answer said</returns>
    private static async Task<string> UploadAsync(LambdaFixture fixture, string privateKey, string path, string content, HttpStatusCode expected)
    {
        using var request = fixture.Host.GetRequest($"/api/v1/lambdas/{privateKey}/files/{path}/content", HttpMethod.Put);

        request.Content = new ByteArrayContent(Encoding.UTF8.GetBytes(content));
        request.Content.Headers.ContentType = new("application/octet-stream");

        using var response = await fixture.Host.GetResponseAsync(request);

        var said = await response.Content.ReadAsStringAsync();

        Assert.AreEqual(expected, response.StatusCode, $"writing {path}: {said}");

        return response.IsSuccessStatusCode ? said : JsonNode.Parse(said)!["message"]!.GetValue<string>();
    }

    private static async Task<string> DownloadAsync(LambdaFixture fixture, string privateKey, string path)
    {
        using var response = await fixture.GetAsync($"/api/v1/lambdas/{privateKey}/files/{path}/content");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, $"reading {path}");

        return await response.Content.ReadAsStringAsync();
    }

    private static async Task<string> CreateDraftAsync(LambdaFixture fixture, string privateKey)
    {
        using var created = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{privateKey}/features", new CreateFeatureRequest("Try"));

        Assert.AreEqual(HttpStatusCode.Created, created.StatusCode, await created.Content.ReadAsStringAsync());

        return (await created.GetContentAsync<FeatureResponse>()).Key;
    }

    private static async Task<DataStoreResponse> StoreAsync(LambdaFixture fixture, string privateKey, string kind)
    {
        using var response = await fixture.GetAsync($"/api/v1/lambdas/{privateKey}/data/{kind}");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync());

        return await response.GetContentAsync<DataStoreResponse>();
    }

    /// <summary>
    /// Where a capability stands for a lambda, as its owner reads it.
    /// </summary>
    private static async Task<JsonNode> StandingAsync(LambdaFixture fixture, string privateKey, string capability)
        => (await JsonAsync(fixture, $"/api/v1/lambdas/{privateKey}/capabilities")).AsArray().Single(c => c!["id"]!.GetValue<string>() == capability)!;

    /// <summary>
    /// How the operator's census counts a capability.
    /// </summary>
    private static async Task<JsonNode> CountedAsync(LambdaFixture fixture, string capability)
        => (await OperatorJsonAsync(fixture, "/api/v1/admin/capabilities")).AsArray().Single(c => c!["id"]!.GetValue<string>() == capability)!["counted"]!;

    /// <summary>
    /// The lambdas waiting for the operator to decide about a capability.
    /// </summary>
    private static async Task<string[]> WaitingAsync(LambdaFixture fixture, string capability)
        => [.. (await OperatorJsonAsync(fixture, $"/api/v1/admin/capabilities/requests?capability={capability}"))["requested"]!.AsArray()
                                                                                                                   .Select(r => r!["publicKey"]!.GetValue<string>())];

    private static async Task<string[]> ListedAsync(LambdaFixture fixture, string query)
        => [.. (await OperatorJsonAsync(fixture, $"/api/v1/admin/lambdas?{query}"))["lambdas"]!.AsArray().Select(l => l!["publicKey"]!.GetValue<string>())];

    private static async Task<JsonNode> JsonAsync(LambdaFixture fixture, string path, HttpMethod? method = null, object? body = null)
    {
        using var response = await fixture.SendAsync(method ?? HttpMethod.Get, path, body);

        var said = await response.Content.ReadAsStringAsync();

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, $"{path}: {said}");

        return JsonNode.Parse(said)!;
    }

    private static async Task<JsonNode> OperatorJsonAsync(LambdaFixture fixture, string path, HttpMethod? method = null, object? body = null)
    {
        using var response = await fixture.SendAsOperatorAsync(method ?? HttpMethod.Get, path, body);

        var said = await response.Content.ReadAsStringAsync();

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, $"{path}: {said}");

        return JsonNode.Parse(said)!;
    }

    #endregion

}
