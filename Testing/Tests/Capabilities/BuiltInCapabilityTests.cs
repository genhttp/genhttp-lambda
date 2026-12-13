using System.Net;

using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Rest.Model;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Deployment.Model;
using GenHTTP.Lambda.Tests.Infrastructure;

using GenHTTP.Testing;

namespace GenHTTP.Lambda.Tests.Capabilities;

/// <summary>
/// The capabilities of the platform's own, denied in a tier: lambdas there
/// cannot name them, from any of their files, and everything else compiles
/// and serves as before.
/// </summary>
[TestClass]
public sealed class BuiltInCapabilityTests
{

    /// <summary>
    /// Code that uses each, with the member it names.
    /// </summary>
    private static readonly (string Capability, string Member, string Route)[] Uses =
    [
        (CapabilityIds.Database, "Database", "async () => { await using var connection = await Database.GetConnectionAsync(); return connection.State.ToString(); }"),
        (CapabilityIds.Workspace, "Workspace", "async () => await Workspace.ReadTextAsync(\"notes.txt\")"),
        (CapabilityIds.Secrets, "Secret", "async () => await Secret.ReadAsync(\"API_KEY\")")
    ];

    [TestMethod]
    public async Task ACapabilityOfThePlatformsDeniedInATierIsNotThereToBeNamed()
    {
        await using var fixture = await LambdaFixture.CreateAsync();

        var sandbox = fixture.Rules.SettingsFor(LambdaTier.Sandbox);

        // where the tier allows them, each compiles, from the snippet and from a file of its own
        foreach (var (capability, _, route) in Uses)
        {
            var allowed = await fixture.Deployments.ValidateAsync(Snippet(route), settings: sandbox);

            Assert.IsTrue(allowed.Success, $"{capability} compiles where the tier allows it: " + Said(allowed));

            var beside = await fixture.Deployments.ValidateAsync(Beside(route), settings: sandbox);

            Assert.IsTrue(beside.Success, $"{capability} compiles in another file where the tier allows it: " + Said(beside));
        }

        foreach (var (capability, _, _) in Uses)
        {
            await fixture.Rules.SaveAsync(capability, new Dictionary<LambdaTier, CapabilityRule> { [LambdaTier.Sandbox] = CapabilityRule.Deny });
        }

        var denied = fixture.Rules.SettingsFor(LambdaTier.Sandbox);

        foreach (var (capability, member, route) in Uses)
        {
            Assert.IsFalse(denied.Grants(capability), $"{capability} is denied in the sandbox now");

            var refused = await fixture.Deployments.ValidateAsync(Snippet(route), settings: denied);

            var why = refused.Diagnostics.FirstOrDefault(d => d.Id == "LAMBDA0004");

            Assert.IsNotNull(why, $"{member} is refused as withheld: " + Said(refused));
            Assert.Contains($"'{member}'", why.Message, "naming what the code named");
            Assert.Contains($"'{capability}'", why.Message, "and the capability it belongs to");

            // the other files reach the members through the scope, which has none of a capability withheld
            var beside = await fixture.Deployments.ValidateAsync(Beside(route), settings: denied);

            var there = beside.Diagnostics.FirstOrDefault(d => d.Id == "LAMBDA0004");

            Assert.IsNotNull(there, $"{member} is refused in another file too: " + Said(beside));
            Assert.AreEqual("store.cs", there.File, "where it is named");
        }

        // code written against SQLite before there were capabilities names it without the member
        var sqlite = await fixture.Deployments.ValidateAsync(Snippet("() => new SqliteConnection(\"Data Source=:memory:\").State.ToString()"), settings: denied);

        Assert.IsTrue(sqlite.Diagnostics.Any(d => d.Id == "LAMBDA0004" && d.Message.Contains("'database'")), "SQLite is the database's, withheld with it: " + Said(sqlite));

        // and a lambda that uses none of them compiles and serves as ever - with
        // Entity Framework and Evolve imported into every file as they were
        var lambda = await fixture.CreateLambdaAsync("plain");

        using (var saved = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{lambda.PrivateKey}/versions", LambdaFixture.Version("""
            return Inline.Create().Get(() => "plain");

            public sealed class Notes(DbContextOptions options) : DbContext(options);
            """)))
        {
            Assert.AreEqual(HttpStatusCode.Created, saved.StatusCode, await saved.Content.ReadAsStringAsync());
        }

        using (var started = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{lambda.PrivateKey}/deployment/start", new DeploymentRequest(null)))
        {
            var outcome = await started.GetContentAsync<DeploymentOutcomeResponse>();

            Assert.IsTrue(outcome.Success, "a lambda that uses no capability is untouched by any being denied: " + string.Join("; ", outcome.Diagnostics.Select(d => d.Message)));
        }

        using var served = await fixture.GetAsync("/", host: "plain.localhost");

        Assert.AreEqual("plain", await served.Content.ReadAsStringAsync());
    }

    #region Helpers

    private static IReadOnlyList<VersionFile> Snippet(string route) => LambdaFixture.Snippet($"return Inline.Create().Get({route});");

    /// <summary>
    /// The same use in a file of its own, which the snippet calls.
    /// </summary>
    private static IReadOnlyList<VersionFile> Beside(string route)
        => VersionFile.FromSent([new LambdaFile(LambdaSource.EntryName, "var store = new Store();\n\nreturn Inline.Create().Get(store.Read());"),
                                 new LambdaFile("store.cs", $"public sealed class Store\n{{\n    public Delegate Read() => {route};\n}}\n")]);

    private static string Said(CompilationOutcome outcome) => string.Join("; ", outcome.Diagnostics.Select(d => $"{d.Id} {d.File}:{d.Line} {d.Message}"));

    #endregion

}
