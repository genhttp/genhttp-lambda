using System.Net;
using System.Net.Http.Json;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Rest.Model;
using GenHTTP.Lambda.Services.Deployment.Model;
using GenHTTP.Lambda.Services.Workspace;
using GenHTTP.Lambda.Tests.Infrastructure;

using GenHTTP.Testing;

namespace GenHTTP.Lambda.Tests.Api;

/// <summary>
/// Whether a lambda may connect to other servers: refused unless its tier
/// includes it or the operator allowed what its owner asked for.
/// </summary>
[TestClass]
public sealed class ConnectivityTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Code that makes a client and never calls out with it: the tests have
    /// no network to call, and compiling is what is decided here.
    /// </summary>
    private const string Connecting = "var http = new System.Net.Http.HttpClient();\nreturn Inline.Create().Get(() => $\"connects {http.Timeout.TotalSeconds}\");";

    private const string Quiet = "return Inline.Create().Get(() => \"quiet\");";

    /// <summary>
    /// Code that only the compiled lambda shows to connect: the keys of a
    /// token's issuer, fetched from its address, which names nothing that
    /// connects.
    /// </summary>
    private const string Feeding = "var keys = () => BearerAuthentication.Create().Issuer(\"https://login.example.com/\");\nreturn Inline.Create().Get(() => \"feeds\");";

    #region What is refused

    /// <summary>
    /// Every way to connect the code guard knows, each with what it is called.
    /// </summary>
    private static readonly (string Code, string How)[] WaysToConnect =
    [
        ("var http = new System.Net.Http.HttpClient();\nreturn Inline.Create();", "a client named in full"),
        ("using System.Net.Http;\n\nreturn Inline.Create();", "the namespace"),
        ("System.Net.Http.HttpClient http = new();\nreturn Inline.Create();", "a target-typed new"),
        ("using System.Net.Sockets;\n\nvar client = new TcpClient();\nreturn Inline.Create();", "a socket"),
        ("var addresses = System.Net.Dns.GetHostAddresses(\"example.com\");\nreturn Inline.Create();", "a name looked up"),
        ("var socket = new System.Net.WebSockets.ClientWebSocket();\nreturn Inline.Create();", "a WebSocket client"),
        ("var mail = new System.Net.Mail.SmtpClient(\"smtp.example.com\");\nreturn Inline.Create();", "a mail client"),
        ("var request = System.Net.WebRequest.Create(\"https://example.com/\");\nreturn Inline.Create();", "a request of old"),
        ("var page = System.Xml.Linq.XDocument.Load(\"https://example.com/feed.xml\");\nreturn Inline.Create();", "XML read from an address"),
        ("var reader = new System.Xml.XmlTextReader(\"https://example.com/feed.xml\");\nreturn Inline.Create();", "an XML reader made with an address"),
        ("var pipe = new System.IO.Pipes.NamedPipeClientStream(\".\", \"/var/run/docker.sock\");\nreturn Inline.Create();", "a socket of the machine"),
        ("return Inline.Create().Add(BearerAuthentication.Create().Issuer(\"https://login.example.com/\"));", "the keys of a token's issuer")
    ];

    [TestMethod]
    public async Task WhatConnectsIsRefusedAsItCompilesUnlessTheLambdaMay()
    {
        await using var fixture = await LambdaFixture.CreateAsync();

        foreach (var (code, how) in WaysToConnect)
        {
            var outcome = await fixture.Deployments.ValidateAsync(LambdaFixture.Snippet(code));

            Assert.IsFalse(outcome.Success, how);

            var refusal = outcome.Diagnostics.FirstOrDefault(d => d.Id == "LAMBDA0003");

            Assert.IsNotNull(refusal, $"{how}: refused for want of connectivity, not for a type that is not there - {string.Join("; ", outcome.Diagnostics.Select(d => $"{d.Id} {d.Message}"))}");
            Assert.Contains("request_capability 'connectivity'", refusal.Message, $"{how}: says how to ask for it");
            Assert.Contains("from the lambda's page", refusal.Message, $"{how}: and what to do instead");
        }

        // an address family, a mail address, XML from a string, encoding for
        // a page - and names of the lambda's own - connect to nothing
        var alike = await fixture.Deployments.ValidateAsync(LambdaFixture.Snippet("""
            using System.Net.Sockets;

            var mail = new System.Net.Mail.MailAddress("someone@example.com");
            var feed = System.Xml.Linq.XDocument.Parse("<feed/>");
            var safe = System.Net.WebUtility.HtmlEncode("<b>");

            return Inline.Create().Get((IRequest request) => new Ping(request.Client.Address?.AddressFamily == AddressFamily.InterNetworkV6, mail.Host, feed.Root!.Name.LocalName, safe));

            record Ping(bool Six, string Host, string Root, string Safe);
            """));

        Assert.IsTrue(alike.Success, "what shares a name with what connects is left alone: " + string.Join("; ", alike.Diagnostics.Select(d => d.Message)));

        // and a lambda that may connect compiles what does
        var connecting = await fixture.Deployments.ValidateAsync(LambdaFixture.Snippet("""
            using System.Net.Http;
            using System.Net.Sockets;

            var http = new HttpClient();
            var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            var feed = async () => System.Xml.Linq.XDocument.Load(await http.GetStreamAsync("https://example.com/feed.xml"));

            return Content.From(Resource.FromString("networking is available"));
            """), settings: fixture.Rules.SettingsFor(LambdaTier.Sandbox).With(CapabilityIds.Connectivity));

        Assert.IsTrue(connecting.Success, string.Join("; ", connecting.Diagnostics.Select(d => d.Message)));
    }

    #endregion

    #region Asking, and deciding

    [TestMethod]
    public async Task AnOwnerAsksTheOperatorDecidesAndTheDecisionHoldsWithoutADeploy()
    {
        await using var fixture = await LambdaFixture.CreateAsync(LambdaFixture.WithPanel);

        var lambda = await fixture.CreateLambdaAsync("weather");

        var first = await ConnectivityOfAsync(fixture, lambda.PrivateKey);

        Assert.AreEqual("Requestable", first.State, "a new lambda may not connect, but ask");
        Assert.IsNull(first.Status, "nothing was asked or decided");
        Assert.IsFalse(await ConnectsAsync(fixture, lambda.PrivateKey));

        using (var declined = await AsOperatorAsync(fixture, HttpMethod.Put, "/api/v1/admin/lambdas/weather/capabilities/connectivity", new CapabilityDecision(false)))
        {
            Assert.AreEqual(HttpStatusCode.Conflict, declined.StatusCode, "declining what nobody asked for is refused");
        }

        using (var empty = await fixture.SendAsync(HttpMethod.Put, $"/api/v1/lambdas/{lambda.PrivateKey}/capabilities/connectivity/request", new CapabilityRequest("   ")))
        {
            Assert.AreEqual(HttpStatusCode.BadRequest, empty.StatusCode, "a request says what it is for");
        }

        Assert.IsNull((await ConnectivityOfAsync(fixture, lambda.PrivateKey)).Status, "nothing was asked");

        // what connects is saved, refused as it goes online - and said, so the owner knows what to ask for
        var refused = await DeployAsync(fixture, lambda.PrivateKey, Connecting);

        Assert.IsFalse(refused.Success);
        Assert.IsTrue(refused.Diagnostics.Any(d => d.Id == "LAMBDA0003"));
        Assert.IsTrue(await ConnectsAsync(fixture, lambda.PrivateKey), "the summary says the newest version connects");

        // asked, and taken back, which leaves the operator nothing to decide
        await AskAsync(fixture, lambda.PrivateKey, "api.example.com");

        using (var withdrawn = await fixture.SendAsync(HttpMethod.Delete, $"/api/v1/lambdas/{lambda.PrivateKey}/capabilities/connectivity/request"))
        {
            Assert.AreEqual(HttpStatusCode.OK, withdrawn.StatusCode);
            var taken = await withdrawn.GetContentAsync<LambdaCapabilityResponse>();

            Assert.IsNull(taken.Status, "nothing is asked any more");
            Assert.AreEqual("Requestable", taken.State, "and it can be asked for again");
        }

        Assert.IsFalse((await ListAsync(fixture)).Requested.Any(e => e.PublicKey == "weather"), "the operator has nothing left to decide");

        var asked = await AskAsync(fixture, lambda.PrivateKey, "  api.open-meteo.com, for the forecast on the front page  ");

        Assert.AreEqual("Requested", asked.Status);
        Assert.AreEqual("api.open-meteo.com, for the forecast on the front page", asked.Purpose);
        Assert.AreEqual("Pending", asked.State, "asking is not being allowed");

        var listed = (await ListAsync(fixture)).Requested.Single(e => e.PublicKey == "weather");

        Assert.AreEqual("api.open-meteo.com, for the forecast on the front page", listed.Purpose, "the operator reads what it is for");
        Assert.IsTrue(listed.Uses, "and that its newest version connects");
        Assert.AreEqual("Ask", listed.Rule, "and that the sandbox asks for it");

        // a preview may connect only where the lambda may
        using var created = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{lambda.PrivateKey}/features", new CreateFeatureRequest("Prices"));

        var feature = await created.GetContentAsync<FeatureResponse>();

        var at = $"/api/v1/lambdas/{lambda.PrivateKey}/features/{feature.Key}";

        using (var saved = await fixture.SendAsync(HttpMethod.Put, $"{at}/files", new FeatureFilesRequest([new LambdaFile(LambdaSource.EntryName, Connecting)])))
        {
            Assert.AreEqual(HttpStatusCode.OK, saved.StatusCode, await saved.Content.ReadAsStringAsync());
        }

        using (var preview = await fixture.SendAsync(HttpMethod.Post, $"{at}/preview/start"))
        {
            Assert.AreEqual(HttpStatusCode.UnprocessableEntity, preview.StatusCode, "a preview may connect only where the lambda may");
        }

        // allowed, what was refused goes online, and the preview is built as the lambda is
        var detail = await DecideAsync(fixture, "weather", new CapabilityDecision(true, "Fine for the forecast"));

        var decided = detail.Capabilities!.Single(c => c.Id == "connectivity");

        Assert.AreEqual("Active", decided.State, "the operator's page shows it allowed");
        Assert.AreEqual("Allowed", decided.Status);
        Assert.IsTrue(decided.Uses, "and that the code uses it");

        var owner = await ConnectivityOfAsync(fixture, lambda.PrivateKey);

        Assert.AreEqual("Active", owner.State);
        Assert.AreEqual("Fine for the forecast", owner.Note, "the owner reads what the operator said");

        Assert.IsTrue((await DeployAsync(fixture, lambda.PrivateKey, null)).Success, "what was refused goes online now");

        Assert.AreEqual("connects 100", await ServedAsync(fixture, "http://weather.localhost/"));

        using (var preview = await fixture.SendAsync(HttpMethod.Post, $"{at}/preview/start"))
        {
            Assert.AreEqual(HttpStatusCode.OK, preview.StatusCode, await preview.Content.ReadAsStringAsync());
        }

        var listing = await ListAsync(fixture);

        Assert.IsFalse(listing.Requested.Any(e => e.PublicKey == "weather"));
        Assert.IsTrue(listing.Decided.Any(e => e.PublicKey == "weather" && e.Status == "Allowed"), "what was allowed stays listed, to be looked at again");

        // taken back, the code that connects stops without a deploy - built again without it, it no longer compiles
        await DecideAsync(fixture, "weather", new CapabilityDecision(false, "It fetches whatever address it is given"));

        using (var stopped = await fixture.GetAsync("http://weather.localhost/"))
        {
            Assert.AreNotEqual(HttpStatusCode.OK, stopped.StatusCode, "built again without connectivity, it no longer compiles");
        }

        // what only the compiled code shows to connect stops as well: the
        // build made while it could is never taken for one that may not
        var feeds = await fixture.CreateLambdaAsync("feeds");

        await AskAsync(fixture, feeds.PrivateKey, "example.com, for its feed");
        await DecideAsync(fixture, "feeds", new CapabilityDecision(true));

        Assert.IsTrue((await DeployAsync(fixture, feeds.PrivateKey, Feeding)).Success, "the keys of an issuer compile where the lambda may connect");
        Assert.AreEqual("feeds", await ServedAsync(fixture, "http://feeds.localhost/"));

        await DecideAsync(fixture, "feeds", new CapabilityDecision(false));

        using (var stopped = await fixture.GetAsync("http://feeds.localhost/"))
        {
            Assert.AreNotEqual(HttpStatusCode.OK, stopped.StatusCode, "built again without connectivity, what fetches the keys of an issuer no longer compiles");
        }

        owner = await ConnectivityOfAsync(fixture, lambda.PrivateKey);

        Assert.AreEqual("Denied", owner.State, "taken back, it may not connect");
        Assert.AreEqual("Declined", owner.Status);
        Assert.AreEqual("It fetches whatever address it is given", owner.Note);

        // asked again, it waits anew - and what was said about the last request does not answer this one
        var anew = await AskAsync(fixture, lambda.PrivateKey, "api.open-meteo.com/forecast, for today's weather on the front page");

        Assert.AreEqual("Requested", anew.Status, "asked again, it waits anew");
        Assert.IsNull(anew.Note, "and what was said about the last request does not answer this one");

        // and allowed again, it is built again with it - still without a deploy
        await DecideAsync(fixture, "weather", new CapabilityDecision(true));

        Assert.AreEqual("connects 100", await ServedAsync(fixture, "http://weather.localhost/"));

        // a string or a comment that mentions a client connects to nothing
        await DeployAsync(fixture, lambda.PrivateKey, "// new HttpClient()\nreturn Inline.Create().Get(() => \"HttpClient\");");

        Assert.IsFalse(await ConnectsAsync(fixture, lambda.PrivateKey), "a string or a comment connects to nothing");

        // a demo never connects, and is changed by nobody
        var demo = await fixture.CreateLambdaAsync("showroom");

        await fixture.MakeDemoAsync("showroom");

        using (var demoAsked = await fixture.SendAsync(HttpMethod.Put, $"/api/v1/lambdas/{demo.PrivateKey}/capabilities/connectivity/request", new CapabilityRequest("anything")))
        {
            Assert.AreEqual(HttpStatusCode.Forbidden, demoAsked.StatusCode, "a demo is changed by nobody");
        }

        using (var demoAllowed = await AsOperatorAsync(fixture, HttpMethod.Put, "/api/v1/admin/lambdas/showroom/capabilities/connectivity", new CapabilityDecision(true)))
        {
            Assert.AreEqual(HttpStatusCode.Forbidden, demoAllowed.StatusCode, "a demo never connects");
        }
    }

    [TestMethod]
    public async Task ALambdaInProductionMayConnectWithoutAskingAndAnAgentIsToldHowToAsk()
    {
        await using var fixture = await LambdaFixture.CreateAsync(LambdaFixture.WithPanel);

        var lambda = await fixture.CreateLambdaAsync("shop");

        await TierAsync(fixture, "shop", "Premium");

        var owner = await ConnectivityOfAsync(fixture, lambda.PrivateKey);

        Assert.AreEqual("Active", owner.State, "a lambda in production may connect");
        Assert.AreEqual("Allow", owner.Rule, "since its tier allows it");
        Assert.IsNull(owner.Status, "without asking");

        await fixture.DeployAsync(lambda.PrivateKey, Connecting);

        Assert.AreEqual("connects 100", await ServedAsync(fixture, "http://shop.localhost/"));

        var asked = await AskAsync(fixture, lambda.PrivateKey, "api.stripe.com, for payments");

        Assert.IsNull(asked.Status, "there is nothing to ask for");
        Assert.AreEqual("Active", asked.State, "the lambda may connect already");
        Assert.IsFalse((await ListAsync(fixture)).Requested.Any(e => e.PublicKey == "shop"));

        // out of the tier, it is built again without it
        await TierAsync(fixture, "shop", "Free");

        using (var stopped = await fixture.GetAsync("http://shop.localhost/"))
        {
            Assert.AreNotEqual(HttpStatusCode.OK, stopped.StatusCode);
        }

        // an agent is told how to ask for it, where it would need it
        var agents = await fixture.CreateLambdaAsync("agent");

        var written = Structured(await CallToolAsync(fixture, "write_code", new JsonObject
        {
            ["privateKey"] = agents.PrivateKey,
            ["files"] = new JsonArray(new JsonObject { ["name"] = "lambda.cs", ["code"] = Connecting }),
            ["deploy"] = true
        }));

        Assert.Contains("request_capability 'connectivity'", Said(written), "the refusal says how to ask");

        var read = Structured(await CallToolAsync(fixture, "read_lambda", new JsonObject { ["privateKey"] = agents.PrivateKey }));

        var standing = read["capabilities"]!["connectivity"]!;

        Assert.AreEqual("Requestable", standing["state"]!.GetValue<string>(), "a lambda of the sandbox may ask for it");
        Assert.IsTrue(standing["uses"]!.GetValue<bool>(), "and its newest version connects");
        Assert.Contains("request_capability 'connectivity'", standing["next"]!.GetValue<string>(), "so it is told how to ask");
        Assert.IsFalse(string.IsNullOrEmpty(standing["requestHint"]?.GetValue<string>()), "and what to say");

        var requested = Structured(await CallToolAsync(fixture, "request_capability", new JsonObject
        {
            ["privateKey"] = agents.PrivateKey,
            ["capability"] = "connectivity",
            ["purpose"] = "api.open-meteo.com, for the forecast"
        }));

        Assert.AreEqual("Pending", requested["entry"]!["state"]!.GetValue<string>());
        Assert.AreEqual("api.open-meteo.com, for the forecast", requested["entry"]!["purpose"]!.GetValue<string>());
        Assert.Contains("tell the user", requested["next"]!.GetValue<string>(), "an agent tells its user rather than waits");

        var where = Structured(await CallToolAsync(fixture, "request_capability", new JsonObject { ["privateKey"] = agents.PrivateKey, ["capability"] = "connectivity" }));

        Assert.AreEqual("Pending", where["entry"]!["state"]!.GetValue<string>(), "without a purpose, it reads where it stands");

        var withdrawn = await CallToolAsync(fixture, "request_capability", new JsonObject
        {
            ["privateKey"] = agents.PrivateKey,
            ["capability"] = "connectivity",
            ["withdraw"] = true
        });

        Assert.AreEqual("Requestable", Structured(withdrawn)["entry"]!["state"]!.GetValue<string>(), "an owner's own agent may take it back");

        var guide = Guide.Section(await Guide.ReadAsync(fixture), "connectivity");

        Assert.Contains("request_capability 'connectivity'", guide);
        Assert.Contains("fetch()", guide, "what a browser may fetch is fetched there");
    }

    #endregion

    #region Helpers

    private static async Task<LambdaCapabilityResponse> AskAsync(LambdaFixture fixture, string privateKey, string purpose)
    {
        using var response = await fixture.SendAsync(HttpMethod.Put, $"/api/v1/lambdas/{privateKey}/capabilities/connectivity/request", new CapabilityRequest(purpose));

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync());

        return await response.GetContentAsync<LambdaCapabilityResponse>();
    }

    private static async Task<AdminLambdaDetail> DecideAsync(LambdaFixture fixture, string publicKey, CapabilityDecision decision)
    {
        using var response = await AsOperatorAsync(fixture, HttpMethod.Put, $"/api/v1/admin/lambdas/{publicKey}/capabilities/connectivity", decision);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync());

        return await response.GetContentAsync<AdminLambdaDetail>();
    }

    private static async Task TierAsync(LambdaFixture fixture, string publicKey, string tier)
    {
        using var response = await AsOperatorAsync(fixture, HttpMethod.Put, $"/api/v1/admin/lambdas/{publicKey}/tier", new TierRequest(tier));

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static async Task<AdminCapabilityRequests> ListAsync(LambdaFixture fixture)
    {
        using var response = await fixture.GetAsOperatorAsync("/api/v1/admin/capabilities/requests?capability=connectivity");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);

        return await response.GetContentAsync<AdminCapabilityRequests>();
    }

    /// <summary>
    /// Where connectivity stands for a lambda, as its owner reads it.
    /// </summary>
    private static async Task<LambdaCapabilityResponse> ConnectivityOfAsync(LambdaFixture fixture, string privateKey)
    {
        using var response = await fixture.GetAsync($"/api/v1/lambdas/{privateKey}/capabilities");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);

        return (await response.GetContentAsync<List<LambdaCapabilityResponse>>()).Single(c => c.Id == "connectivity");
    }

    /// <summary>
    /// Whether the summary of a lambda says its code connects to other servers.
    /// </summary>
    private static async Task<bool> ConnectsAsync(LambdaFixture fixture, string privateKey)
    {
        using var response = await fixture.GetAsync($"/api/v1/lambdas/{privateKey}/summary");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);

        var summary = await response.GetContentAsync<LambdaSummaryResponse>();

        return summary.Capabilities!.Single(c => c.Id == "connectivity").Uses == true;
    }

    /// <summary>
    /// Saves the code, when there is any, and tries to put the newest version online.
    /// </summary>
    private static async Task<DeploymentOutcomeResponse> DeployAsync(LambdaFixture fixture, string privateKey, string? code)
    {
        if (code != null)
        {
            using var saved = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{privateKey}/versions", LambdaFixture.Version(code));

            Assert.AreEqual(HttpStatusCode.Created, saved.StatusCode);
        }

        using var response = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{privateKey}/deployment/start", new DeploymentRequest(null));

        return await response.GetContentAsync<DeploymentOutcomeResponse>();
    }

    private static async Task<HttpResponseMessage> AsOperatorAsync(LambdaFixture fixture, HttpMethod method, string path, object? body = null)
    {
        using var request = fixture.Host.GetRequest(path, method);

        request.Headers.Add("X-Admin-Token", LambdaFixture.OperatorToken);

        if (body != null)
        {
            request.Content = JsonContent.Create(body, options: Json);
        }

        return await fixture.Host.GetResponseAsync(request);
    }

    private static async Task<string> ServedAsync(LambdaFixture fixture, string address)
    {
        using var served = await fixture.GetAsync(address);

        Assert.AreEqual(HttpStatusCode.OK, served.StatusCode, address);

        return await served.GetContentAsync();
    }

    private static JsonObject Structured(JsonObject answer) => (JsonObject)answer["result"]!["structuredContent"]!;

    /// <summary>
    /// An answer as it reads, its quotes not escaped as JSON escapes them.
    /// </summary>
    private static string Said(JsonNode answer) => answer.ToJsonString(new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    private static async Task<JsonObject> CallToolAsync(LambdaFixture fixture, string tool, JsonObject arguments)
    {
        using var request = fixture.Host.GetRequest("/mcp", HttpMethod.Post);

        request.Headers.Add("Accept", "application/json, text/event-stream");

        var message = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = 1,
            ["method"] = "tools/call",
            ["params"] = new JsonObject { ["name"] = tool, ["arguments"] = arguments }
        };

        request.Content = new StringContent(message.ToJsonString(), System.Text.Encoding.UTF8, "application/json");

        using var response = await fixture.Host.GetResponseAsync(request);

        return (JsonObject)JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
    }

    #endregion

}
