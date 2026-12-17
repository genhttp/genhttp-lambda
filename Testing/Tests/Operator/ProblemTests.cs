using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Rest.Model;
using GenHTTP.Lambda.Services.Background;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Problems;
using GenHTTP.Lambda.Services.UsageReports;
using GenHTTP.Lambda.Tests.Infrastructure;

using GenHTTP.Testing;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Tests.Operator;

/// <summary>
/// What keeps going wrong with a lambda is a problem of the operator's: seen
/// on the dashboard, in Problems and on the lambda's page, dismissed or
/// resolved by the operator, and over by itself where its cause goes.
/// </summary>
[TestClass]
public sealed class ProblemTests
{

    /// <summary>
    /// Code that connects to other servers, which compiles only where the
    /// lambda may: what the operator takes back, it no longer builds.
    /// </summary>
    private const string Connecting = "var http = new System.Net.Http.HttpClient();\nreturn Inline.Create().Get(() => $\"connects {http.Timeout.TotalSeconds}\");";

    private const string Quiet = "return Inline.Create().Get(() => \"quiet\");";

    #region A lambda

    /// <summary>
    /// One installation, emptied of lambdas between one story and the next:
    /// the problems are counted across all of them.
    /// </summary>
    [TestMethod]
    public async Task ALambdaThatStopsBuildingIsAProblemUntilItBuildsAgain()
    {
        var orders = new OrdersCapability();

        await using var fixture = await LambdaFixture.CreateWithCapabilityAsync(orders, LambdaFixture.WithPanel);

        await TheOperatorFollowsABuildThatFailsAsync(fixture);
        await fixture.DeleteEveryLambdaAsync();
        await TakenOfflineOrBlockedItIsNoProblemAnymoreAsync(fixture);
        await fixture.DeleteEveryLambdaAsync();
        await DeletedItsProblemsAreOverAndWhatIsLeftOfItIsOneAsync(fixture, orders);
    }

    private static async Task TheOperatorFollowsABuildThatFailsAsync(LambdaFixture fixture)
    {
        var weather = await ConnectingAsync(fixture, "weather");

        Assert.AreEqual(0, (await OverviewAsync(fixture)).Attention.Problems.Open, "nothing went wrong yet");

        // the operator takes back what it was allowed: built again without it, it no longer compiles
        await DecideAsync(fixture, "weather", false);

        await FailsAsync(fixture, "weather");

        var attention = (await OverviewAsync(fixture)).Attention.Problems;

        Assert.AreEqual(1, attention.Open, "the dashboard counts the problem");
        CollectionAssert.AreEqual(new[] { "weather" }, attention.Lambdas.ToArray(), "and names the lambda");
        CollectionAssert.AreEqual(new[] { "lambda-build" }, attention.Kinds.ToArray());

        var listed = await ListAsync(fixture, "state=open");

        var problem = listed.Problems.Single();

        Assert.AreEqual("lambda-build", problem.Kind);
        Assert.AreEqual("open", problem.State);
        Assert.AreEqual("weather", problem.Lambda!.PublicKey, "Problems names the lambda");
        Assert.AreEqual(2, problem.Lambda.Version, "and the version it has online");
        Assert.IsFalse(problem.Lambda.Deleted);
        Assert.StartsWith("Version 2 does not build", problem.Summary, "and says what went wrong");
        Assert.IsNull(problem.Details, "a list carries no details");
        Assert.AreEqual(1, listed.Counts.Open);

        var read = await ReadAsync(fixture, problem.Id);

        Assert.IsTrue(read.Details!.Diagnostics.Any(d => d.Id == "LAMBDA0003" && d.Severity == "Error"), "every diagnostic of the build is kept");
        CollectionAssert.AreEqual(new[] { fixture.Options.Node }, read.Trail.Nodes.ToArray(), "the server that saw it");
        CollectionAssert.AreEqual(new[] { fixture.Options.Release }, read.Trail.Releases.ToArray(), "and its release");
        Assert.AreEqual(fixture.Options.Release, read.Trail.NewestRelease);
        Assert.DoesNotContain(weather.PrivateKey, await RawAsync(fixture, $"/api/v1/admin/problems/{problem.Id}"), "no editor key");
        Assert.DoesNotContain("HttpClient()", read.Details.Diagnostics.Select(d => d.Message).Aggregate("", string.Concat) + read.Summary,
                              "and none of its code beyond what the compiler named");

        var page = await LambdaPageAsync(fixture, "weather");

        Assert.AreEqual(problem.Id, page.Problems!.Single().Id, "the lambda's page shows it");

        // said in the lambda's log, as an error, with what the compiler said
        var logged = (await fixture.LogAsync(LogLevel.Error, "weather")).Where(l => l.Text.StartsWith("Failed to build version 2 of lambda #", StringComparison.Ordinal)).ToList();

        Assert.IsNotEmpty(logged, "the failed build is an error in the lambda's log");
        Assert.Contains("LAMBDA0003", logged[0].Text, "with every diagnostic");
        Assert.AreEqual("error", logged[0].Level);

        // dismissed, it leaves the counts - and stays dismissed as it happens again
        var dismissed = await DecideProblemAsync(fixture, problem.Id, "dismiss", "Known: the owner is moving it to a proxy");

        Assert.AreEqual("dismissed", dismissed.State);
        Assert.AreEqual("Known: the owner is moving it to a proxy", dismissed.Trail.DismissedNote);
        Assert.IsNotNull(dismissed.Trail.Dismissed);
        Assert.AreEqual(0, (await OverviewAsync(fixture)).Attention.Problems.Open, "a dismissed problem is not counted");
        Assert.IsEmpty((await ListAsync(fixture, "state=open")).Problems, "nor listed with the open ones");

        Assert.IsTrue((await fixture.LogAsync(LogLevel.Information)).Any(l => l.Text == $"Dismissed problem #{problem.Id} by operator"), "what the operator did is logged");

        // the server restarts, and the build fails again
        await RestartAsync(fixture, weather);
        await FailsAsync(fixture, "weather");

        var again = await ReadAsync(fixture, problem.Id);

        Assert.AreEqual("dismissed", again.State, "happening again, it stays dismissed");
        Assert.AreEqual(2, again.Occurrences, "and is counted on");
        Assert.IsGreaterThan(read.LastSeen, again.LastSeen, "seen last now");
        Assert.AreEqual(0, (await OverviewAsync(fixture)).Attention.Problems.Open, "and the dashboard stays quiet");

        using (var twice = await fixture.SendAsOperatorAsync(HttpMethod.Post, $"/api/v1/admin/problems/{problem.Id}/dismiss", new ProblemDecision()))
        {
            Assert.AreEqual(HttpStatusCode.OK, twice.StatusCode, "dismissing it again changes nothing");
        }

        // allowed again, it builds - and is over by itself
        await AskAsync(fixture, weather.PrivateKey);
        await DecideAsync(fixture, "weather", true);

        Assert.AreEqual("connects 100", await ServedAsync(fixture, "weather"));

        var healed = await ReadAsync(fixture, problem.Id);

        Assert.AreEqual("resolved", healed.State, "what works again is resolved");
        Assert.AreEqual("healed", healed.Trail.Resolution);
        Assert.IsEmpty((await LambdaPageAsync(fixture, "weather")).Problems!, "and off the lambda's page");

        // taken back again, it is a problem of its own, open - the one before stays as it was closed
        await DecideAsync(fixture, "weather", false);
        await FailsAsync(fixture, "weather");

        var fresh = (await ListAsync(fixture, "state=open")).Problems.Single();

        Assert.AreNotEqual(problem.Id, fresh.Id, "breaking again after it healed is a new problem");
        Assert.AreEqual("open", fresh.State, "and an open one, whatever became of the last");
        Assert.AreEqual("resolved", (await ReadAsync(fixture, problem.Id)).State, "the one before is kept as it was");
        Assert.AreEqual(1, (await OverviewAsync(fixture)).Attention.Problems.Open);

        // resolved by the operator, what happens again is new as well
        var resolved = await DecideProblemAsync(fixture, fresh.Id, "resolve", "Told the owner");

        Assert.AreEqual("operator", resolved.Trail.Resolution);
        Assert.AreEqual("Told the owner", resolved.Trail.ResolvedNote);

        using (var closed = await fixture.SendAsOperatorAsync(HttpMethod.Post, $"/api/v1/admin/problems/{fresh.Id}/dismiss", new ProblemDecision()))
        {
            Assert.AreEqual(HttpStatusCode.Conflict, closed.StatusCode, "a resolved problem is history");
        }

        await RestartAsync(fixture, weather);
        await FailsAsync(fixture, "weather");

        var third = (await ListAsync(fixture, "state=open")).Problems.Single();

        Assert.AreNotEqual(fresh.Id, third.Id, "failing after the operator resolved it is new");

        // another version going online is the end of what the one before did
        await fixture.DeployAsync(weather.PrivateKey, Quiet);

        var deployed = await ReadAsync(fixture, third.Id);

        Assert.AreEqual("resolved", deployed.State, "another version online resolves the problem of the one before");
        Assert.AreEqual("deployed", deployed.Trail.Resolution);
        Assert.AreEqual(0, (await OverviewAsync(fixture)).Attention.Problems.Open);

        var all = await ListAsync(fixture, "lambda=weather");

        Assert.AreEqual(3, all.Counts.Resolved, "every problem the lambda had is kept, resolved");
        Assert.AreEqual(3, all.Matched);

        using (var unknown = await fixture.GetAsOperatorAsync("/api/v1/admin/problems?state=forgotten"))
        {
            Assert.AreEqual(HttpStatusCode.BadRequest, unknown.StatusCode, "there is no such state");
        }

        using (var missing = await fixture.GetAsOperatorAsync("/api/v1/admin/problems/999999"))
        {
            Assert.AreEqual(HttpStatusCode.NotFound, missing.StatusCode);
        }

        using (var anonymous = await fixture.GetAsync("/api/v1/admin/problems"))
        {
            Assert.AreEqual(HttpStatusCode.Unauthorized, anonymous.StatusCode, "the problems are the operator's");
        }
    }

    private static async Task TakenOfflineOrBlockedItIsNoProblemAnymoreAsync(LambdaFixture fixture)
    {
        await ConnectingAsync(fixture, "stopped");
        await ConnectingAsync(fixture, "blocked");

        await DecideAsync(fixture, "stopped", false);
        await DecideAsync(fixture, "blocked", false);

        await FailsAsync(fixture, "stopped");
        await FailsAsync(fixture, "blocked");

        Assert.AreEqual(2, (await OverviewAsync(fixture)).Attention.Problems.Open);

        using (var stopped = await fixture.SendAsOperatorAsync(HttpMethod.Post, "/api/v1/admin/lambdas/stopped/deployment/stop"))
        {
            Assert.AreEqual(HttpStatusCode.OK, stopped.StatusCode, await stopped.Content.ReadAsStringAsync());
        }

        using (var blocked = await fixture.SendAsOperatorAsync(HttpMethod.Post, "/api/v1/admin/lambdas/blocked/block", new BlockRequest("Fetches whatever it is given")))
        {
            Assert.AreEqual(HttpStatusCode.OK, blocked.StatusCode, await blocked.Content.ReadAsStringAsync());
        }

        Assert.AreEqual("offline", (await ListAsync(fixture, "lambda=stopped")).Problems.Single().Trail.Resolution, "taken offline, what it had online is no problem");
        Assert.AreEqual("blocked", (await ListAsync(fixture, "lambda=blocked")).Problems.Single().Trail.Resolution, "nor blocked");
        Assert.AreEqual(0, (await OverviewAsync(fixture)).Attention.Problems.Open);

        // lifted, so the next story starts without it
        using var lifted = await fixture.SendAsOperatorAsync(HttpMethod.Delete, "/api/v1/admin/lambdas/blocked/block");

        Assert.AreEqual(HttpStatusCode.OK, lifted.StatusCode);
    }

    private static async Task DeletedItsProblemsAreOverAndWhatIsLeftOfItIsOneAsync(LambdaFixture fixture, OrdersCapability orders)
    {
        await ConnectingAsync(fixture, "leaving");

        await DecideAsync(fixture, "leaving", false);
        await FailsAsync(fixture, "leaving");

        var build = (await ListAsync(fixture, "lambda=leaving")).Problems.Single();

        // the order system does not answer as the lambda is deleted: what it keeps of it stays
        orders.Unreachable = "The order system does not answer.";

        try
        {
            using var deleted = await fixture.SendAsOperatorAsync(HttpMethod.Delete, "/api/v1/admin/lambdas/leaving");

            Assert.AreEqual(HttpStatusCode.NoContent, deleted.StatusCode, await deleted.Content.ReadAsStringAsync());
        }
        finally
        {
            orders.Unreachable = null;
        }

        var ended = await ReadAsync(fixture, build.Id);

        Assert.AreEqual("resolved", ended.State, "deleted, what it had online is no problem");
        Assert.AreEqual("deleted", ended.Trail.Resolution);
        Assert.AreEqual("leaving", ended.Lambda!.PublicKey, "and it is still named by the key it had");
        Assert.IsTrue(ended.Lambda.Deleted);

        var left = (await ListAsync(fixture, "state=open&kind=orphaned-data")).Problems.Single();

        Assert.AreEqual("leaving", left.Lambda!.PublicKey, "what is left of it says whose it was");
        Assert.IsTrue(left.Lambda.Deleted);

        var read = await ReadAsync(fixture, left.Id);

        Assert.AreEqual(OrdersCapability.Key, read.Details!.Name, "and which capability kept it");
        Assert.Contains("does not answer", read.Details.Message!);

        Assert.HasCount(1, (await ListAsync(fixture, "lambda=leaving&state=open")).Problems, "listed by the key it had");

        // removed by hand, the operator closes it
        var resolved = await DecideProblemAsync(fixture, left.Id, "resolve", "Removed in the order system");

        Assert.AreEqual("operator", resolved.Trail.Resolution);
        Assert.AreEqual(0, (await OverviewAsync(fixture)).Attention.Problems.Open);
    }

    #endregion

    #region Several servers

    /// <summary>
    /// An installation updated one server after another: the servers of the
    /// release before still run what the new one refuses, and their building
    /// it says nothing about the new release.
    /// </summary>
    [TestMethod]
    public async Task AProblemSeenByANewerReleaseIsNotTakenForHealedByAnOlderOne()
    {
        var directory = Scratch();

        string privateKey;

        long id;

        await using (var newer = await LambdaFixture.CreateAsync(o => LambdaFixture.WithPanel(o) with { DataDirectory = directory, Release = "0.18.0", Node = "node-a" }))
        {
            privateKey = (await ConnectingAsync(newer, "weather")).PrivateKey;

            await DecideAsync(newer, "weather", false);
            await FailsAsync(newer, "weather");

            id = (await ListAsync(newer, "state=open")).Problems.Single().Id;
        }

        SqliteConnection.ClearAllPools();

        await using (var older = await LambdaFixture.CreateAsync(o => LambdaFixture.WithPanel(o) with { DataDirectory = directory, Release = "0.17.0", Node = "node-b" }))
        {
            await AskAsync(older, privateKey);
            await DecideAsync(older, "weather", true);

            Assert.AreEqual("connects 100", await ServedAsync(older, "weather"), "the older server builds it");

            Assert.AreEqual("open", (await ReadAsync(older, id)).State, "which says nothing about the release that saw it fail");

            // where it fails on the older one as well, that is the same problem
            await DecideAsync(older, "weather", false);
            await FailsAsync(older, "weather");

            var both = await ReadAsync(older, id);

            CollectionAssert.AreEqual(new[] { "node-a", "node-b" }, both.Trail.Nodes.ToArray(), "seen by both servers, the last at the end");
            CollectionAssert.AreEqual(new[] { "0.17.0", "0.18.0" }, both.Trail.Releases.ToArray(), "and both releases, the newest last");
            Assert.AreEqual("0.18.0", both.Trail.NewestRelease);
            Assert.AreEqual(2, both.Occurrences, "counted on one problem");

            await AskAsync(older, privateKey);
            await DecideAsync(older, "weather", true);
        }

        SqliteConnection.ClearAllPools();

        await using (var newest = await LambdaFixture.CreateAsync(o => LambdaFixture.WithPanel(o) with { DataDirectory = directory, Release = "0.18.1", Node = "node-a" }))
        {
            Assert.AreEqual("connects 100", await ServedAsync(newest, "weather"));

            var healed = await ReadAsync(newest, id);

            Assert.AreEqual("resolved", healed.State, "a newer release building it heals it");
            Assert.AreEqual("healed", healed.Trail.Resolution);
        }
    }

    #endregion

    #region PostgreSQL

    /// <summary>
    /// An installation keeping its records in PostgreSQL keeps its problems
    /// there as one on SQLite does: one active problem of a lambda's version, a
    /// new one beside the one that was resolved, and what is left of a lambda
    /// that was deleted.
    /// </summary>
    [TestMethod]
    public async Task AnInstallationOnPostgreSqlKeepsItsProblemsAsAnyOther()
    {
        await using var database = await TestDatabase.CreateAsync();

        await using var fixture = await LambdaFixture.CreateCommunityAsync(LambdaFixture.WithPanel, database.Integration);

        var lambda = await fixture.CreateLambdaAsync("tides");

        await AskAsync(fixture, lambda.PrivateKey);
        await DecideAsync(fixture, "tides", true);
        await fixture.DeployAsync(lambda.PrivateKey, Connecting);

        await DecideAsync(fixture, "tides", false);
        await FailsAsync(fixture, "tides", paths: true);

        var problem = (await ListAsync(fixture, "state=open")).Problems.Single();

        Assert.AreEqual("lambda-build", problem.Kind, "the version online that no longer builds is a problem");

        await DecideProblemAsync(fixture, problem.Id, "dismiss", "The owner knows");

        await RestartAsync(fixture, lambda);
        await FailsAsync(fixture, "tides", paths: true);

        var again = await ReadAsync(fixture, problem.Id);

        Assert.AreEqual("dismissed", again.State, "seen again, it stays dismissed");
        Assert.AreEqual(2, again.Occurrences, "and is counted on, in the same record");

        // healed, then broken again: a new problem beside the one that was resolved
        await AskAsync(fixture, lambda.PrivateKey);
        await DecideAsync(fixture, "tides", true);

        Assert.AreEqual("connects 100", await ServedAsync(fixture, "tides", paths: true));
        Assert.AreEqual("healed", (await ReadAsync(fixture, problem.Id)).Trail.Resolution);

        await DecideAsync(fixture, "tides", false);
        await FailsAsync(fixture, "tides", paths: true);

        var fresh = (await ListAsync(fixture, "state=open")).Problems.Single();

        Assert.AreNotEqual(problem.Id, fresh.Id, "a resolved problem does not keep a new one from opening");

        using (var deleted = await fixture.SendAsOperatorAsync(HttpMethod.Delete, "/api/v1/admin/lambdas/tides"))
        {
            Assert.AreEqual(HttpStatusCode.NoContent, deleted.StatusCode, await deleted.Content.ReadAsStringAsync());
        }

        var gone = await ReadAsync(fixture, fresh.Id);

        Assert.AreEqual("deleted", gone.Trail.Resolution, "deleting the lambda is the end of its problems");
        Assert.IsTrue(gone.Lambda!.Deleted, "which name it by the key it had");
        Assert.AreEqual("tides", gone.Lambda.PublicKey);
        Assert.AreEqual(0, (await OverviewAsync(fixture)).Attention.Problems.Open);
    }

    #endregion

    #region The installation's own

    /// <summary>
    /// What the platform does by itself - the usage report, its jobs, the
    /// demos - is a problem where it keeps failing, and over where it works.
    /// </summary>
    [TestMethod]
    public async Task WhatThePlatformDoesItselfIsAProblemWhereItKeepsFailing()
    {
        await using var collector = FakeCollector.Start();

        var directory = Scratch();

        await using (var fixture = await LambdaFixture.CreateCommunityAsync(o => LambdaFixture.WithPanel(o) with { DataDirectory = directory, UsageReportUrl = collector.Url }))
        {
            await TheUsageReportIsAProblemUntilOneArrivesAsync(fixture, collector);
            await AJobFailingInARowIsAProblemUntilItSucceedsAsync(fixture);
            await ADemoThatCannotBePreparedIsAProblemUntilItIsAsync(fixture);

            // and one that does not arrive is left for the next server
            collector.Answer = HttpStatusCode.ServiceUnavailable;

            await Reports(fixture).SendAsync();

            Assert.AreEqual(1, (await OverviewAsync(fixture)).Attention.Problems.Open);
        }

        SqliteConnection.ClearAllPools();

        // which sends none: switched off, a report that did not arrive is no problem
        await using (var off = await LambdaFixture.CreateCommunityAsync(o => LambdaFixture.WithPanel(o) with { DataDirectory = directory, UsageReportUrl = null }))
        {
            await off.Platform.Services.GetServices<IBackgroundJob>().OfType<UsageReportJob>().Single().ExecuteAsync(CancellationToken.None);

            var report = (await ListAsync(off, "kind=usage-report&state=resolved")).Problems.OrderByDescending(p => p.Id).First();

            Assert.AreEqual("disabled", report.Trail.Resolution, "switched off, what did not arrive is over");
            Assert.AreEqual(0, (await OverviewAsync(off)).Attention.Problems.Open);
        }
    }

    private static async Task TheUsageReportIsAProblemUntilOneArrivesAsync(LambdaFixture fixture, FakeCollector collector)
    {
        collector.Answer = HttpStatusCode.ServiceUnavailable;

        await Reports(fixture).SendAsync();
        await Reports(fixture).SendAsync();

        var attention = (await OverviewAsync(fixture)).Attention.Problems;

        Assert.AreEqual(1, attention.Open, "a report that did not arrive is a problem, once");
        CollectionAssert.AreEqual(new[] { "usage-report" }, attention.Kinds.ToArray());
        Assert.IsEmpty(attention.Lambdas, "about no lambda");

        var problem = (await ListAsync(fixture, "kind=usage-report")).Problems.Single();

        Assert.AreEqual(2, problem.Occurrences, "counted every time it did not arrive");
        Assert.IsNull(problem.Lambda);
        Assert.StartsWith("The usage report did not arrive", problem.Summary);

        collector.Answer = HttpStatusCode.NoContent;

        await Reports(fixture).SendAsync();

        var arrived = await ReadAsync(fixture, problem.Id);

        Assert.AreEqual("resolved", arrived.State, "one arriving is the end of it");
        Assert.AreEqual("healed", arrived.Trail.Resolution);
    }

    private static async Task AJobFailingInARowIsAProblemUntilItSucceedsAsync(LambdaFixture fixture)
    {
        var job = new FlakyJob { Failing = true };

        var reporter = fixture.Platform.Services.GetRequiredService<IProblemReporter>();
        var logger = fixture.Platform.Services.GetRequiredService<ILogger<BackgroundScheduler>>();

        await using (var scheduler = new BackgroundScheduler([job], logger, reporter))
        {
            scheduler.Start();

            await job.RanAsync(JobStreak.Problem);
        }

        var problem = (await ListAsync(fixture, "kind=job&state=open")).Problems.Single();

        var said = Regex.Match(problem.Summary, $"^The job {FlakyJob.Called} failed ([0-9]+) times in a row: {Regex.Escape(FlakyJob.Failure)}$");

        Assert.IsTrue(said.Success, $"failing in a row is a problem: {problem.Summary}");

        // the job may run once more before the scheduler stops
        Assert.IsGreaterThanOrEqualTo(JobStreak.Problem, int.Parse(said.Groups[1].Value, CultureInfo.InvariantCulture), "from the third failure in a row on");

        var read = await ReadAsync(fixture, problem.Id);

        Assert.AreEqual(FlakyJob.Called, read.Details!.Name);
        Assert.Contains(FlakyJob.Failure, read.Details.Message!, "with what it failed with");

        // the server starts again, and the job works
        job.Failing = false;

        await using (var scheduler = new BackgroundScheduler([job], logger, reporter))
        {
            scheduler.Start();

            await job.RanAsync(job.Runs + 1);
        }

        var over = await ReadAsync(fixture, problem.Id);

        Assert.AreEqual("resolved", over.State, "succeeding, it is over");
        Assert.AreEqual("healed", over.Trail.Resolution);
    }

    private static async Task ADemoThatCannotBePreparedIsAProblemUntilItIsAsync(LambdaFixture fixture)
    {
        await RuleAsync(fixture, "database", "Deny");

        await fixture.SeedDemosAsync();

        var demos = (await ListAsync(fixture, "kind=demo&state=open")).Problems;

        Assert.IsNotEmpty(demos, "a demo that keeps records where the demos may keep none is not prepared");

        var crud = demos.Select(d => d.Id).ToList();

        var read = await ReadAsync(fixture, demos[0].Id);

        Assert.StartsWith("demo-", read.Details!.Name!, "named by the demo");
        Assert.Contains("could not be prepared", read.Summary);

        await RuleAsync(fixture, "database", "Allow");

        await fixture.SeedDemosAsync();

        foreach (var id in crud)
        {
            Assert.AreEqual("healed", (await ReadAsync(fixture, id)).Trail.Resolution, "prepared, it is over");
        }
    }

    #endregion

    #region Helpers

    private static string Scratch() => Path.Combine(Path.GetTempPath(), "genhttp-lambda-tests", Guid.NewGuid().ToString("n"));

    private static IUsageReportService Reports(LambdaFixture fixture) => fixture.Platform.Services.GetRequiredService<IUsageReportService>();

    private static async Task RuleAsync(LambdaFixture fixture, string capability, string rule)
    {
        using var response = await fixture.SendAsOperatorAsync(HttpMethod.Put, $"/api/v1/admin/capabilities/{capability}",
                                                               new AdminCapabilityRules(new Dictionary<string, string> { ["Demo"] = rule }));

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    /// <summary>
    /// A lambda that may connect, with code that does online.
    /// </summary>
    private static async Task<LambdaResponse> ConnectingAsync(LambdaFixture fixture, string publicKey)
    {
        var lambda = await fixture.CreateLambdaAsync(publicKey);

        await AskAsync(fixture, lambda.PrivateKey);
        await DecideAsync(fixture, publicKey, true);

        await fixture.DeployAsync(lambda.PrivateKey, Connecting);

        Assert.AreEqual("connects 100", await ServedAsync(fixture, publicKey));

        return lambda;
    }

    private static async Task AskAsync(LambdaFixture fixture, string privateKey)
    {
        using var response = await fixture.SendAsync(HttpMethod.Put, $"/api/v1/lambdas/{privateKey}/capabilities/connectivity/request", new CapabilityRequest("api.example.com, for the forecast"));

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static async Task DecideAsync(LambdaFixture fixture, string publicKey, bool allow)
    {
        using var response = await fixture.SendAsOperatorAsync(HttpMethod.Put, $"/api/v1/admin/lambdas/{publicKey}/capabilities/connectivity", new CapabilityDecision(allow));

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static async Task<string> ServedAsync(LambdaFixture fixture, string publicKey, bool paths = false)
    {
        using var response = await fixture.GetAsync(AddressOf(publicKey, paths));

        var content = await response.GetContentAsync();

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, content);

        return content;
    }

    /// <summary>
    /// A visitor finds the lambda failing, as it is built again.
    /// </summary>
    private static async Task FailsAsync(LambdaFixture fixture, string publicKey, bool paths = false)
    {
        using var response = await fixture.GetAsync(AddressOf(publicKey, paths));

        Assert.AreEqual(HttpStatusCode.InternalServerError, response.StatusCode, $"{publicKey} no longer builds");
    }

    /// <summary>
    /// Where a lambda answers: at a subdomain of its own, as on the cloud, or
    /// below /lambda/, as on the community edition.
    /// </summary>
    private static string AddressOf(string publicKey, bool paths)
        => paths ? $"/lambda/{publicKey}/" : $"http://{publicKey}.localhost/";

    /// <summary>
    /// What a restart does to what a lambda serves: nothing is built anymore.
    /// </summary>
    private static async Task RestartAsync(LambdaFixture fixture, LambdaResponse lambda)
        => fixture.Deployments.EvictAll((await fixture.Lambdas.GetIdAsync(lambda.PrivateKey))!.Value);

    private static async Task<AdminOverviewResponse> OverviewAsync(LambdaFixture fixture)
    {
        using var response = await fixture.GetAsOperatorAsync("/api/v1/admin/overview");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);

        return await response.GetContentAsync<AdminOverviewResponse>();
    }

    private static async Task<AdminProblemPage> ListAsync(LambdaFixture fixture, string query)
    {
        using var response = await fixture.GetAsOperatorAsync($"/api/v1/admin/problems?{query}");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync());

        return await response.GetContentAsync<AdminProblemPage>();
    }

    private static async Task<AdminProblem> ReadAsync(LambdaFixture fixture, long id)
    {
        using var response = await fixture.GetAsOperatorAsync($"/api/v1/admin/problems/{id}");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync());

        return await response.GetContentAsync<AdminProblem>();
    }

    private static async Task<string> RawAsync(LambdaFixture fixture, string path)
    {
        using var response = await fixture.GetAsOperatorAsync(path);

        return await response.Content.ReadAsStringAsync();
    }

    private static async Task<AdminProblem> DecideProblemAsync(LambdaFixture fixture, long id, string decision, string? note)
    {
        using var response = await fixture.SendAsOperatorAsync(HttpMethod.Post, $"/api/v1/admin/problems/{id}/{decision}", new ProblemDecision(note));

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync());

        return await response.GetContentAsync<AdminProblem>();
    }

    private static async Task<AdminLambdaDetail> LambdaPageAsync(LambdaFixture fixture, string publicKey)
    {
        using var response = await fixture.GetAsOperatorAsync($"/api/v1/admin/lambdas/{publicKey}");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);

        return await response.GetContentAsync<AdminLambdaDetail>();
    }

    #endregion

}

/// <summary>
/// A job of the platform that fails while it is told to, and counts its runs.
/// </summary>
file sealed class FlakyJob : IBackgroundJob
{

    public const string Called = "flaky";

    public const string Failure = "The flaky job failed.";

    private int _runs;

    public bool Failing { get; set; }

    public int Runs => Volatile.Read(ref _runs);

    public string Name => Called;

    public TimeSpan Interval => TimeSpan.FromMilliseconds(10);

    public ValueTask ExecuteAsync(CancellationToken cancellation)
    {
        Interlocked.Increment(ref _runs);

        return Failing ? throw new InvalidOperationException(Failure) : ValueTask.CompletedTask;
    }

    /// <summary>
    /// Waits until it ran so often.
    /// </summary>
    public async Task RanAsync(int times)
    {
        var until = DateTime.UtcNow.AddSeconds(30);

        while (Runs < times)
        {
            Assert.IsLessThan(until, DateTime.UtcNow, $"the job ran {Runs} of {times} times");

            await Task.Delay(10);
        }
    }

}
