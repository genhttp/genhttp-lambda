using System.Diagnostics;
using System.Net;

using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Rest.Model;
using GenHTTP.Lambda.Tests.Infrastructure;

using GenHTTP.Testing;

namespace GenHTTP.Lambda.Tests.Lambdas;

/// <summary>
/// A lambda that hangs while starting up times out, releases its slot,
/// cancels when stopped or deleted, and never blocks other lambdas.
/// </summary>
[TestClass]
public sealed class DeploymentIsolationTests
{

    [TestMethod]
    public async Task AHungLambdaTimesOutAndReleasesItsSlot()
    {
        await using var fixture = await LambdaFixture.CreateAsync(o => o with { ExecutionTimeout = TimeSpan.FromSeconds(1) });

        var stalled = await fixture.CreateLambdaAsync("stalled");

        // synchronous blocking before the first await (e.g. blocking I/O or a tight loop)
        // must still time out rather than holding the slot indefinitely
        using (var saved = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{stalled.PrivateKey}/versions",
                                                   LambdaFixture.Version("""
                                                       var until = DateTime.UtcNow.AddSeconds(3);
                                                       while (DateTime.UtcNow < until) { }
                                                       return Content.From(Resource.FromString("too-late"));
                                                       """)))
        {
            Assert.AreEqual(HttpStatusCode.Created, saved.StatusCode);
        }

        using (var response = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{stalled.PrivateKey}/deployment/start", new DeploymentRequest(null)))
        {
            var result = await response.GetContentAsync<DeploymentOutcomeResponse>();

            Assert.IsFalse(result.Success);
            Assert.IsTrue(result.Diagnostics.Any(d => d.Message.Contains("did not start within 1 seconds", StringComparison.Ordinal)),
                          "expected startup timeout diagnostic, got: " + string.Join("; ", result.Diagnostics.Select(d => d.Message)));
        }

        // once timed out, the slot is free and a fixed version deploys immediately
        await fixture.DeployAsync(stalled.PrivateKey, "return Content.From(Resource.FromString(\"recovered\"));");

        using (var live = await fixture.GetAsync("http://stalled.localhost/"))
        {
            Assert.AreEqual(HttpStatusCode.OK, live.StatusCode);
            Assert.AreEqual("recovered", await live.GetContentAsync());
        }

        // an asynchronous hang during startup times out as well, and a fault after abandonment is observed
        using (var saved = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{stalled.PrivateKey}/versions",
                                                   LambdaFixture.Version("""
                                                       await Task.Delay(TimeSpan.FromMilliseconds(1500));
                                                       if (DateTime.UtcNow.Year > 2000) throw new InvalidOperationException("faulted after timeout");
                                                       return Content.From(Resource.FromString("never"));
                                                       """)))
        {
            Assert.AreEqual(HttpStatusCode.Created, saved.StatusCode);
        }

        using (var response = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{stalled.PrivateKey}/deployment/start", new DeploymentRequest(null)))
        {
            var result = await response.GetContentAsync<DeploymentOutcomeResponse>();

            Assert.IsFalse(result.Success);
            Assert.IsTrue(result.Diagnostics.Any(d => d.Message.Contains("did not start within 1 seconds", StringComparison.Ordinal)));
        }

        // a custom handler whose PrepareAsync hangs also times out
        using (var saved = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{stalled.PrivateKey}/versions",
                                                   LambdaFixture.Version("""
                                                       return new SlowHandler();

                                                       sealed class SlowHandler : IHandler
                                                       {
                                                           public async ValueTask PrepareAsync(GenHTTP.Api.Infrastructure.IServer server)
                                                               => await Task.Delay(TimeSpan.FromSeconds(10));

                                                           public ValueTask<IResponse?> HandleAsync(IRequest request)
                                                               => ValueTask.FromResult<IResponse?>(null);
                                                       }
                                                       """)))
        {
            Assert.AreEqual(HttpStatusCode.Created, saved.StatusCode);
        }

        using (var response = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{stalled.PrivateKey}/deployment/start", new DeploymentRequest(null)))
        {
            var result = await response.GetContentAsync<DeploymentOutcomeResponse>();

            Assert.IsFalse(result.Success);
            Assert.IsTrue(result.Diagnostics.Any(d => d.Message.Contains("did not prepare within 1 seconds", StringComparison.Ordinal)),
                          "expected prepare timeout diagnostic, got: " + string.Join("; ", result.Diagnostics.Select(d => d.Message)));
        }

        // a TimeoutException thrown by the lambda's own startup is reported as its own failure
        using (var saved = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{stalled.PrivateKey}/versions",
                                                   LambdaFixture.Version("""
                                                       await Task.Yield();
                                                       if (DateTime.UtcNow.Year > 2000) throw new TimeoutException("upstream timed out");
                                                       return Content.From(Resource.FromString("never"));
                                                       """)))
        {
            Assert.AreEqual(HttpStatusCode.Created, saved.StatusCode);
        }

        using (var response = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{stalled.PrivateKey}/deployment/start", new DeploymentRequest(null)))
        {
            var result = await response.GetContentAsync<DeploymentOutcomeResponse>();

            Assert.IsFalse(result.Success);
            Assert.IsTrue(result.Diagnostics.Any(d => d.Message.Contains("upstream timed out", StringComparison.Ordinal)),
                          "expected lambda's own TimeoutException message, got: " + string.Join("; ", result.Diagnostics.Select(d => d.Message)));
        }
    }

    [TestMethod]
    public async Task AHungLambdaDoesNotBlockOtherLambdasAndStopsOnEviction()
    {
        await using var fixture = await LambdaFixture.CreateAsync(o => o with { ExecutionTimeout = TimeSpan.FromSeconds(30) });

        var stalled = await fixture.CreateLambdaAsync("stalled");
        var neighbor = await fixture.CreateLambdaAsync("neighbor");

        using (var saved = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{stalled.PrivateKey}/versions",
                                                   LambdaFixture.Version("""
                                                       Console.WriteLine("stalled-entered");
                                                       await Task.Delay(TimeSpan.FromSeconds(60));
                                                       return Content.From(Resource.FromString("never"));
                                                       """)))
        {
            Assert.AreEqual(HttpStatusCode.Created, saved.StatusCode);
        }

        // start deploying the hung lambda and wait until it has passed compilation and entered startup
        var stalledDeploy = fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{stalled.PrivateKey}/deployment/start", new DeploymentRequest(null));

        await WaitForLogAsync(fixture, stalled.PublicKey, "stalled-entered");

        Assert.IsFalse(stalledDeploy.IsCompleted, "stalled lambda should still be hanging in startup");

        // another lambda must deploy and serve immediately without waiting for the stalled slot
        await fixture.DeployAsync(neighbor.PrivateKey, "return Content.From(Resource.FromString(\"neighbor-ok\"));");

        using (var response = await fixture.GetAsync("http://neighbor.localhost/"))
        {
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            Assert.AreEqual("neighbor-ok", await response.GetContentAsync());
        }

        Assert.IsFalse(stalledDeploy.IsCompleted, "neighbor finished while stalled lambda was still blocked");

        // stopping the stalled lambda cancels its in-flight startup promptly instead of waiting 30 seconds
        var watch = Stopwatch.StartNew();

        using (var stopped = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{stalled.PrivateKey}/deployment/stop"))
        {
            Assert.AreEqual(HttpStatusCode.OK, stopped.StatusCode);
        }

        using (var stalledResponse = await stalledDeploy.WaitAsync(TimeSpan.FromSeconds(5)))
        {
            Assert.IsLessThan(10.0, watch.Elapsed.TotalSeconds, "stopping must cancel an in-flight startup promptly");

            var result = await stalledResponse.GetContentAsync<DeploymentOutcomeResponse>();

            Assert.IsFalse(result.Success);
            Assert.IsTrue(result.Diagnostics.Any(d => d.Message.Contains("stopped or deleted", StringComparison.Ordinal)),
                          "expected cancellation diagnostic, got: " + string.Join("; ", result.Diagnostics.Select(d => d.Message)));
        }

        // deleting a lambda whose startup is hanging also cancels the in-flight build promptly
        var doomed = await fixture.CreateLambdaAsync("doomed");

        using (var saved = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{doomed.PrivateKey}/versions",
                                                   LambdaFixture.Version("""
                                                       Console.WriteLine("doomed-entered");
                                                       await Task.Delay(TimeSpan.FromSeconds(60));
                                                       return Content.From(Resource.FromString("never"));
                                                       """)))
        {
            Assert.AreEqual(HttpStatusCode.Created, saved.StatusCode);
        }

        var doomedDeploy = fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{doomed.PrivateKey}/deployment/start", new DeploymentRequest(null));

        await WaitForLogAsync(fixture, doomed.PublicKey, "doomed-entered");

        using (var deleted = await fixture.SendAsync(HttpMethod.Delete, $"/api/v1/lambdas/{doomed.PrivateKey}"))
        {
            Assert.AreEqual(HttpStatusCode.NoContent, deleted.StatusCode);
        }

        using (var doomedResponse = await doomedDeploy.WaitAsync(TimeSpan.FromSeconds(5)))
        {
            Assert.IsTrue(doomedResponse.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.UnprocessableEntity,
                          $"expected NotFound or UnprocessableEntity after deleting hung lambda, got {doomedResponse.StatusCode}");
        }

        // cancelling a caller waiting on a slot or in-flight startup unblocks cleanly
        var cancelled = await fixture.CreateLambdaAsync("cancelled");

        using (var saved = await fixture.SendAsync(HttpMethod.Post, $"/api/v1/lambdas/{cancelled.PrivateKey}/versions",
                                                   LambdaFixture.Version("""
                                                       Console.WriteLine("cancelled-entered");
                                                       await Task.Delay(TimeSpan.FromSeconds(60));
                                                       return Content.From(Resource.FromString("never"));
                                                       """)))
        {
            Assert.AreEqual(HttpStatusCode.Created, saved.StatusCode);
        }

        var id = (await fixture.Lambdas.GetIdAsync(cancelled.PrivateKey))!.Value;
        var info = (await fixture.Catalog.GetAsync(cancelled.PrivateKey))!;
        var settings = fixture.Rules.SettingsFor(LambdaTier.Sandbox);

        using var callerCts = new CancellationTokenSource();

        var activeCall = fixture.Versions.DeployAsync(cancelled.PrivateKey, null, cancellation: callerCts.Token).AsTask();

        await WaitForLogAsync(fixture, cancelled.PublicKey, "cancelled-entered");

        // a second caller waiting for the same slot unblocks when its own token is cancelled
        using var waiterCts = new CancellationTokenSource();

        var waiterCall = fixture.Deployments.ActivateAsync(id, info.LatestVersion!.Value, settings, waiterCts.Token).AsTask();

        await Task.Delay(50);

        await waiterCts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => waiterCall.WaitAsync(TimeSpan.FromSeconds(5)));

        // cancelling the active caller cancels its startup and releases the slot
        await callerCts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => activeCall.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    private static async Task WaitForLogAsync(LambdaFixture fixture, string publicKey, string marker)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);

        while (DateTime.UtcNow < deadline)
        {
            var lines = await fixture.LogAsync(lambda: publicKey);

            if (lines.Any(l => l.Text.Contains(marker, StringComparison.Ordinal)))
            {
                return;
            }

            await Task.Delay(50);
        }

        Assert.Fail($"Timed out waiting for log marker '{marker}' of lambda '{publicKey}'.");
    }

}
