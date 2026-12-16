using System.Net;
using System.Text.Json.Nodes;

using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Databases;
using GenHTTP.Lambda.Configuration;
using GenHTTP.Lambda.Data;
using GenHTTP.Lambda.Tests.Infrastructure;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace GenHTTP.Lambda.Tests.Capabilities;

/// <summary>
/// What was decided about the lambdas of an installation before there were
/// capabilities - whether each may connect to other servers, which data each
/// switched on, what each tier allowed - stands as it stood once it is kept
/// as capabilities.
/// </summary>
/// <remarks>
/// Each database once: what a release before wrote, read by this one. The
/// tiers' rules for connecting were saved by the operator on SQLite (as
/// <c>limits.{tier}.connectivity</c>) and never on PostgreSQL, where they are
/// what the host's options say.
/// </remarks>
[TestClass]
public sealed class CapabilityMigrationTests
{

    #region Tests

    [TestMethod]
    public async Task AnInstallationOnSqliteKeepsWhatWasDecidedAboutItsLambdas()
    {
        var directory = EarlierRecords.NewDirectory();

        var options = new LambdaOptions { DataDirectory = directory };

        await EarlierRecords.SeedAsync(EarlierRecords.Sqlite(PlatformFiles.Records(options.DataDirectory)), "GenHTTP.Lambda.Data.Migrations", "35", Before + Saved);

        SqliteConnection.ClearAllPools();

        await using var fixture = await LambdaFixture.CreateAsync(o => LambdaFixture.WithPanel(o with { DataDirectory = directory }));

        // saved: the sandbox connects, production asks, the system does not
        await AssertKeptAsync(fixture, sandboxConnects: true, productionConnects: false, systemConnects: false);
    }

    [TestMethod]
    public async Task AnInstallationOnPostgreSqlKeepsWhatWasDecidedAboutItsLambdas()
    {
        await using var database = await TestDatabase.CreateAsync();

        var directory = EarlierRecords.NewDirectory();

        await using (var provider = database.Integration.Build(new IntegrationContext(directory, NullLoggerFactory.Instance)))
        {
            await provider.PrepareAsync();

            await EarlierRecords.SeedAsync(() => provider.OpenAsync(DatabaseStore.Platform), "GenHTTP.Lambda.Data.PostgreSql", "10", Before);
        }

        await using var fixture = await LambdaFixture.CreateCommunityAsync(o => LambdaFixture.WithPanel(o with { DataDirectory = directory }), database.Integration);

        // never saved: as the options say - the sandbox asks, production and the system connect
        await AssertKeptAsync(fixture, sandboxConnects: false, productionConnects: true, systemConnects: true);
    }

    #endregion

    #region Expectations

    private static async Task AssertKeptAsync(LambdaFixture fixture, bool sandboxConnects, bool productionConnects, bool systemConnects)
    {
        var asked = await ConnectivityAsync(fixture, "key-asked");

        Assert.AreEqual("Requested", asked["status"]?.GetValue<string>(), "a request waits as it waited");
        Assert.IsFalse(Connects(asked), "and connects nothing until it is allowed, whatever its tier does");
        Assert.AreEqual("the weather service, for the forecast", asked["purpose"]?.GetValue<string>(), "with what its owner said of it");

        var allowed = await ConnectivityAsync(fixture, "key-allowed");

        Assert.AreEqual("Allowed", allowed["status"]?.GetValue<string>());
        Assert.IsTrue(Connects(allowed), "what the operator allowed stays allowed");
        Assert.AreEqual("payments", allowed["purpose"]?.GetValue<string>());
        Assert.AreEqual("fine for the shop", allowed["note"]?.GetValue<string>(), "with what the operator said deciding it");

        var declined = await ConnectivityAsync(fixture, "key-declined");

        Assert.AreEqual("Declined", declined["status"]?.GetValue<string>());
        Assert.IsFalse(Connects(declined), "what the operator declined stays declined, in a tier that connects or not");
        Assert.AreEqual("not for scraping", declined["note"]?.GetValue<string>());

        Assert.AreEqual(sandboxConnects, Connects(await ConnectivityAsync(fixture, "key-trying")),
                        "a sandbox nothing was decided about connects as its tier did");
        Assert.AreEqual(productionConnects, Connects(await ConnectivityAsync(fixture, "key-shop")), "and so does production");
        Assert.AreEqual(systemConnects, Connects(await ConnectivityAsync(fixture, "key-core")), "and the system");
        Assert.IsFalse(Connects(await ConnectivityAsync(fixture, "key-demo")), "a demo never connected");

        var queue = await JsonAsync(fixture, "/api/v1/admin/capabilities/requests?capability=connectivity", asOperator: true);

        CollectionAssert.AreEqual(new[] { "asked" }, Keys(queue["requested"]!), "the operator finds what waits as before");
        CollectionAssert.AreEquivalent(new[] { "allowed", "declined" }, Keys(queue["decided"]!), "and what was decided");
        Assert.Contains("which servers it connects to", queue["requested"]![0]!["chooses"]!.GetValue<string>(),
                        "and what the lambda's code would choose, allowed");

        var tools = await fixture.AnswerAsync("list_capability_requests", new JsonObject { ["capability"] = "connectivity" });

        Assert.Contains("which servers it connects to", tools["waiting"]![0]!["chooses"]!.GetValue<string>(), "the operator's tools say the same");

        var rules = await fixture.AnswerAsync("list_capabilities");

        Assert.Contains("which servers it connects to", rules["capabilities"]!.AsArray().Single(c => c!["id"]!.GetValue<string>() == "connectivity")!["chooses"]!.GetValue<string>(),
                        "and so do the tiers' rules, which allow it for every lambda of a tier");

        var switched = await DataAsync(fixture, "key-asked");

        Assert.IsTrue(switched["database"], "a database switched on stays on");
        Assert.IsFalse(switched["workspace"], "a workspace switched off stays off");
        Assert.IsFalse(switched["secrets"], "and what was never switched is as it comes");

        var untouched = await DataAsync(fixture, "key-allowed");

        Assert.IsTrue(untouched["workspace"], "a workspace nobody switched is on");
        Assert.IsFalse(untouched["secrets"], "secrets switched off again stay off");
        Assert.IsFalse(untouched["database"], "and a database nobody switched on is off");
    }

    #endregion

    #region Rows from before

    private static string Day => DateTime.UtcNow.Date.AddHours(1).ToString("yyyy-MM-ddTHH:mm:ssZ");

    /// <summary>
    /// Lambdas of every tier, a connectivity request in every state, and data
    /// switched on, off and never.
    /// </summary>
    private static string Before => $"""
        INSERT INTO lambdas (id, public_key, private_key, tier, created, modified, editor_view, connectivity, connectivity_changed, connectivity_purpose, connectivity_note) VALUES
            (2001, 'asked', 'key-asked', 0, '{Day}', '{Day}', 1, 0, '{Day}', 'the weather service, for the forecast', NULL),
            (2002, 'allowed', 'key-allowed', 0, '{Day}', '{Day}', 1, 1, '{Day}', 'payments', 'fine for the shop'),
            (2003, 'declined', 'key-declined', 1, '{Day}', '{Day}', 1, 2, '{Day}', 'everything', 'not for scraping'),
            (2004, 'trying', 'key-trying', 0, '{Day}', '{Day}', 1, NULL, NULL, NULL, NULL),
            (2005, 'shop', 'key-shop', 1, '{Day}', '{Day}', 1, NULL, NULL, NULL, NULL),
            (2006, 'core', 'key-core', 2, '{Day}', '{Day}', 1, NULL, NULL, NULL, NULL),
            (2007, 'demo', 'key-demo', 3, '{Day}', '{Day}', 1, NULL, NULL, NULL, NULL);

        INSERT INTO data_stores (lambda_id, kind, enabled, changed) VALUES
            (2001, 'database', TRUE, '{Day}'),
            (2001, 'workspace', FALSE, '{Day}'),
            (2002, 'secrets', FALSE, '{Day}');
        """;

    /// <summary>
    /// What the operator saved of the tiers, on SQLite only.
    /// </summary>
    private static string Saved => """

        INSERT INTO settings (key, value) VALUES
            ('limits.sandbox.connectivity', 'true'),
            ('limits.production.connectivity', 'false'),
            ('limits.system.connectivity', 'false');
        """;

    #endregion

    #region Helpers

    private static string[] Keys(JsonNode listed) => [.. listed.AsArray().Select(l => l!["publicKey"]!.GetValue<string>())];

    private static async Task<JsonNode> ConnectivityAsync(LambdaFixture fixture, string key)
        => (await JsonAsync(fixture, $"/api/v1/lambdas/{key}/capabilities")).AsArray().Single(c => c!["id"]!.GetValue<string>() == "connectivity")!;

    private static bool Connects(JsonNode connectivity) => connectivity["state"]!.GetValue<string>() == "Active";

    private static async Task<Dictionary<string, bool>> DataAsync(LambdaFixture fixture, string key)
        => (await JsonAsync(fixture, $"/api/v1/lambdas/{key}/data")).AsArray().ToDictionary(k => k!["kind"]!.GetValue<string>(), k => k!["enabled"]!.GetValue<bool>());

    private static async Task<JsonNode> JsonAsync(LambdaFixture fixture, string path, bool asOperator = false)
    {
        using var response = asOperator ? await fixture.GetAsOperatorAsync(path) : await fixture.GetAsync(path);

        var body = await response.Content.ReadAsStringAsync();

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, $"{path}: {body}");

        return JsonNode.Parse(body)!;
    }

    #endregion

}
