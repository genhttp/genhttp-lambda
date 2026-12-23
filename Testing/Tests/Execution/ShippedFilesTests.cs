using System.Net;

using GenHTTP.Lambda.Rest.Model;
using GenHTTP.Lambda.Server;
using GenHTTP.Lambda.Services.Deployment.Model;
using GenHTTP.Lambda.Tests.Infrastructure;

using GenHTTP.Testing;

namespace GenHTTP.Lambda.Tests.Execution;

/// <summary>
/// What visitors get of the files a lambda ships in resources/: a website, a
/// single page application or plain files, each served from its directory.
/// </summary>
[TestClass]
public sealed class ShippedFilesTests
{

    /// <remarks>
    /// On every engine the platform runs on, since each serves a directory
    /// its own way: the io_uring engine natively, from descriptors it opened
    /// once, which no other engine shows. That one runs on Linux only.
    /// </remarks>
    [TestMethod]
    public async Task WhatALambdaShipsIsServedFromItsDirectoryOnEveryEngine()
    {
        LambdaEngine[] engines = OperatingSystem.IsLinux() ? [LambdaEngine.Internal, LambdaEngine.Ioxide] : [LambdaEngine.Internal];

        foreach (var engine in engines)
        {
            await using var fixture = await LambdaFixture.CreateAsync(server: new ServerSettings { Engine = engine });

            await AWebsiteIsServedFromTheFolderItNamesAsync(fixture, engine);

            await AnAppAnswersAPathOfItsOwnWithItsPageAsync(fixture, engine);

            await ANewVersionIsServedAsItShipsAsync(fixture, engine);

            await AFolderThatIsNotShippedIsNamedWithThoseThatAreAsync(fixture, engine);
        }
    }

    #region Scenarios

    private static async Task AWebsiteIsServedFromTheFolderItNamesAsync(LambdaFixture fixture, LambdaEngine engine)
    {
        var lambda = await fixture.CreateLambdaAsync("website");

        await fixture.DeployAsync(lambda.PrivateKey, [
            new LambdaFile(LambdaSource.EntryName, "return Layout.Create().Add(\"api\", Inline.Create().Get(() => \"from the api\")).Add(Resources.Website(\"web\"));"),
            new LambdaFile("resources/web/index.html", "<!doctype html><p>the front page</p>"),
            new LambdaFile("resources/web/about/index.html", "<!doctype html><p>about us</p>"),
            new LambdaFile("resources/web/style.css", Teal),
            new LambdaFile("resources/drafts/unpublished.html", "<!doctype html><p>not yet</p>")
        ]);

        Assert.Contains("the front page", await ServedAsync(fixture, "http://website.localhost/"), $"{engine}: the folder's index.html at the root");
        Assert.Contains("about us", await ServedAsync(fixture, "http://website.localhost/about/"), $"{engine}: and a folder's below it");
        Assert.AreEqual("from the api", await ServedAsync(fixture, "http://website.localhost/api"), $"{engine}: beside what the code answers itself");

        using (var style = await fixture.GetAsync("http://website.localhost/style.css"))
        {
            Assert.AreEqual(HttpStatusCode.OK, style.StatusCode, $"{engine}: a file of the folder");
            Assert.AreEqual("text/css", style.Content.Headers.ContentType?.MediaType, $"{engine}: as what it is");
            Assert.AreEqual(Teal, await style.Content.ReadAsStringAsync(), $"{engine}: whole");
        }

        using (var head = await fixture.SendAsync(HttpMethod.Head, "http://website.localhost/style.css"))
        {
            Assert.AreEqual(HttpStatusCode.OK, head.StatusCode, $"{engine}: asked for without its body");
            Assert.AreEqual(Teal.Length, head.Content.Headers.ContentLength, $"{engine}: saying how long it is");
            Assert.IsEmpty(await head.Content.ReadAsByteArrayAsync(), $"{engine}: and sending none of it");
        }

        foreach (var (path, what) in new[] { ("/missing.html", "a file the folder does not have"), ("/drafts/unpublished.html", "a folder the code did not name"),
                                             ("/../drafts/unpublished.html", "a folder beside it, reached by going up") })
        {
            using var missing = await fixture.GetAsync($"http://website.localhost{path}");

            Assert.AreNotEqual(HttpStatusCode.OK, missing.StatusCode, $"{engine}: {what} is not served");
            Assert.DoesNotContain("not yet", await missing.GetContentAsync(), $"{engine}: {what} gives nothing of it away");
        }
    }

    private static async Task AnAppAnswersAPathOfItsOwnWithItsPageAsync(LambdaFixture fixture, LambdaEngine engine)
    {
        var lambda = await fixture.CreateLambdaAsync("app");

        await fixture.DeployAsync(lambda.PrivateKey, [
            new LambdaFile(LambdaSource.EntryName, "return Resources.App(\"app\");"),
            new LambdaFile("resources/app/index.html", "<!doctype html><div id=\"root\">the app's page</div>"),
            new LambdaFile("resources/app/assets/app.js", Script)
        ]);

        Assert.Contains("the app's page", await ServedAsync(fixture, "http://app.localhost/"), $"{engine}: its page at the root");
        Assert.Contains("the app's page", await ServedAsync(fixture, "http://app.localhost/orders/42"), $"{engine}: and at a path the app routes itself");

        using var script = await fixture.GetAsync("http://app.localhost/assets/app.js");

        Assert.AreEqual(HttpStatusCode.OK, script.StatusCode, $"{engine}: its files as they are");
        Assert.AreEqual(Script, await script.Content.ReadAsStringAsync(), $"{engine}: whole");

        // the page for a script that is not there is a syntax error in the browser, and for a
        // robots.txt what a crawler takes for its rules
        foreach (var missing in new[] { "assets/old.js", "robots.txt", ".well-known/security.txt" })
        {
            using var nothing = await fixture.GetAsync($"http://app.localhost/{missing}");

            Assert.AreEqual(HttpStatusCode.NotFound, nothing.StatusCode, $"{engine}: {missing} is a file it does not have, not a path it routes");
        }

        await fixture.DeployAsync(lambda.PrivateKey, [
            new LambdaFile(LambdaSource.EntryName, "return Resources.App(\"app\").ServerSideRouting(ignoreFiles: false);"),
            new LambdaFile("resources/app/index.html", "<!doctype html><div id=\"root\">the app's page</div>")
        ]);

        Assert.Contains("the app's page", await ServedAsync(fixture, "http://app.localhost/users/john.doe"), $"{engine}: unless it says its routes may look like one");
    }

    private static async Task ANewVersionIsServedAsItShipsAsync(LambdaFixture fixture, LambdaEngine engine)
    {
        var lambda = await fixture.CreateLambdaAsync("versioned");

        LambdaFile Code() => new(LambdaSource.EntryName, "return Resources.Website(\"web\");");

        await fixture.DeployAsync(lambda.PrivateKey, [
            Code(),
            new LambdaFile("resources/web/index.html", "<!doctype html><p>the first version</p>"),
            new LambdaFile("resources/web/about/index.html", "<!doctype html><p>about us</p>"),
            new LambdaFile("resources/web/style.css", Teal)
        ]);

        // read once, so a handler that kept what it opened would keep it
        Assert.AreEqual(Teal, await ServedAsync(fixture, "http://versioned.localhost/style.css"), engine.ToString());

        // a file of the same length, which a check of sizes alone would miss
        await fixture.DeployAsync(lambda.PrivateKey, [
            Code(),
            new LambdaFile("resources/web/index.html", "<!doctype html><p>the second version</p>"),
            new LambdaFile("resources/web/style.css", Navy)
        ]);

        Assert.Contains("the second version", await ServedAsync(fixture, "http://versioned.localhost/"), $"{engine}: the page of the version online");
        Assert.AreEqual(Navy, await ServedAsync(fixture, "http://versioned.localhost/style.css"), $"{engine}: and its files, not those opened before");

        using var dropped = await fixture.GetAsync("http://versioned.localhost/about/");

        Assert.AreNotEqual(HttpStatusCode.OK, dropped.StatusCode, $"{engine}: a page the version no longer ships is gone");
    }

    private static async Task AFolderThatIsNotShippedIsNamedWithThoseThatAreAsync(LambdaFixture fixture, LambdaEngine engine)
    {
        var lambda = await fixture.CreateLambdaAsync("misnamed");

        using (var saved = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{lambda.PrivateKey}/versions", new VersionRequest([
                   new LambdaFile(LambdaSource.EntryName, "return Resources.Website(\"site\");"),
                   new LambdaFile("resources/web/index.html", "<!doctype html><p>the page</p>")
               ])))
        {
            Assert.AreEqual(HttpStatusCode.Created, saved.StatusCode, $"{engine}: it compiles, since a folder is named by a string");
        }

        using var started = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{lambda.PrivateKey}/deployment/start", new DeploymentRequest(null));

        var outcome = await started.GetContentAsync<DeploymentOutcomeResponse>();

        Assert.IsFalse(outcome.Success, $"{engine}: it does not go online serving nothing");

        var said = string.Join(" ", outcome.Diagnostics.Select(d => d.Message));

        Assert.Contains("no folder called 'site'", said, $"{engine}: saying which folder is not there");
        Assert.Contains("web", said, $"{engine}: and which are");
    }

    #endregion

    #region Helpers

    private const string Teal = "p { color: teal; }";

    private const string Navy = "p { color: navy; }";

    private const string Script = "document.title = 'the app';";

    private static async Task<string> ServedAsync(LambdaFixture fixture, string address)
    {
        using var served = await fixture.GetAsync(address);

        Assert.AreEqual(HttpStatusCode.OK, served.StatusCode, address);

        return await served.Content.ReadAsStringAsync();
    }

    #endregion

}
