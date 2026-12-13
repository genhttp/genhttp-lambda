using System.IO.Compression;
using System.Net;

using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Rest.Model;
using GenHTTP.Lambda.Services.Deployment.Model;
using GenHTTP.Lambda.Tests.Git;
using GenHTTP.Lambda.Tests.Infrastructure;

using GenHTTP.Testing;

namespace GenHTTP.Lambda.Tests.Capabilities;

/// <summary>
/// A capability a host adds - the order system of an organization - which
/// lambdas use only where the operator lets them, and whose data follows a
/// lambda through its drafts and its end.
/// </summary>
[TestClass]
public sealed class HostCapabilityTests
{

    private const string Counting = "return Inline.Create().Get(async () => OrderFormat.Of(await Orders.CountAsync()));";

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

        // allowed in its tier: the same version compiles, bound to the system
        await fixture.Rules.SaveAsync(OrdersCapability.Key, new Dictionary<LambdaTier, CapabilityRule> { [LambdaTier.Sandbox] = CapabilityRule.Allow });

        var deployed = await DeployAsync(fixture, lambda.PrivateKey, null);

        Assert.IsTrue(deployed.Success, "compiles once it may: " + string.Join("; ", deployed.Diagnostics.Select(d => d.Message)));

        Assert.AreEqual("3 orders", await ServedAsync(fixture, lambda.PublicKey), "the lambda reaches the system through the member it was handed");

        orders.Count = 5;

        Assert.AreEqual("5 orders", await ServedAsync(fixture, lambda.PublicKey), "and asks it as it is now");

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

        // gone: what the system kept for the lambda goes with it
        using (var deleted = await fixture.SendAsync(HttpMethod.Delete, $"/api/v1/lambdas/{lambda.PrivateKey}"))
        {
            Assert.IsTrue(deleted.IsSuccessStatusCode, await deleted.Content.ReadAsStringAsync());
        }

        Assert.Contains($"delete all {id}", orders.Calls, "a lambda that is deleted takes what it kept with it");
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
