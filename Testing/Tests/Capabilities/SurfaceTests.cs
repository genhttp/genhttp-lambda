using Acme.Orders;
using Acme.Orders.Exposing;

using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Deployment.Compilation;
using GenHTTP.Lambda.Tests.Infrastructure;

using Microsoft.Extensions.DependencyInjection;

namespace GenHTTP.Lambda.Tests.Capabilities;

/// <summary>
/// What a capability says lambdas may use of it - its surface - is checked
/// as the platform starts, and named by what lambdas compile against.
/// </summary>
[TestClass]
public sealed class SurfaceTests
{

    /// <summary>
    /// Surfaces that are wrong, each with what the platform says as it
    /// refuses to start with it.
    /// </summary>
    private static readonly (Func<ICapabilityBuilder> Capability, string[] Said, string What)[] Wrong =
    [
        (() => Surfaced([], new CapabilitySurface([typeof(System.Net.Mail.SmtpClient).Assembly], [], [], CapabilityClaim.Nothing, [])),
         ["offers the assembly System.Net.Mail, which is not its own"], "an assembly that is not the capability's"),

        (() => Surfaced([typeof(IOrders).Assembly], new CapabilitySurface([], ["Acme.Order"], [], CapabilityClaim.Nothing, [])),
         ["offers the namespace 'Acme.Order', which has no public type in its own assemblies (Acme.Orders.Contracts)"], "a namespace that is not there"),

        (() => Surfaced([], new CapabilitySurface([], [], [typeof(string)], CapabilityClaim.Nothing, [])),
         ["offers System.String, which is no public type of its own assemblies"], "a type of what every lambda has, offered"),

        (() => Surfaced([], new CapabilitySurface([], [], [], new CapabilityClaim([], [typeof(System.Net.Http.HttpClient)], []), [])),
         ["claims System.Net.Http.HttpClient, which is in an assembly of the capability 'connectivity'"], "a type of another capability's assembly, claimed"),

        (() => Surfaced([], new CapabilitySurface([], [], [], new CapabilityClaim([], [typeof(System.Net.Mail.SmtpClient)], []), [])),
         ["the type System.Net.Mail.SmtpClient is claimed by the capability 'connectivity' already"], "what another capability claims, claimed"),

        (() => Surfaced([], new CapabilitySurface([], [], [], new CapabilityClaim(["Acme.Nothing"], [], []), [])),
         ["claims the namespace 'Acme.Nothing', which has no public type in what every lambda is handed"], "a namespace that is not there, claimed"),

        (() => Surfaced([], new CapabilitySurface([], [], [], CapabilityClaim.Nothing, [typeof(string).GetMethod(nameof(string.Trim), Type.EmptyTypes)!])),
         ["refuses System.String.Trim(), which it neither offers nor claims"], "a member that is not the capability's, refused"),

        (() => new SurfacedCapability("exposing", new CapabilityCompilation([typeof(IExposingOrders).Assembly], ["Acme.Orders.Exposing"],
                                                                            new CapabilitySurface([], ["Acme.Orders.Exposing"], [], CapabilityClaim.Nothing, []),
                                                                            new CapabilityBinding("Exposing", typeof(IExposingOrders)))),
         ["hands over System.Net.Http.HttpClient through Acme.Orders.Exposing.IExposingOrders.Client, which is the capability 'connectivity''s",
          "hands over System.Reflection.Assembly through Acme.Orders.Exposing.IExposingOrders.OriginAsync, which the platform refuses to every lambda"],
         "a contract that hands over what a lambda granted it may not use")
    ];

    [TestMethod]
    public async Task ASurfaceThatIsWrongKeepsThePlatformFromStarting()
    {
        foreach (var (capability, said, what) in Wrong)
        {
            Exception? refused = null;

            try
            {
                await using var fixture = await LambdaFixture.CreateWithCapabilityAsync(capability());
            }
            catch (Exception e)
            {
                refused = e;
            }

            Assert.IsNotNull(refused, $"{what}: the platform does not start");

            var message = string.Join(" | ", Chain(refused).Select(e => e.Message));

            foreach (var part in said)
            {
                Assert.Contains(part, message, $"{what}: says what is wrong");
            }

            var id = ((ICapability)capability()).Id;

            Assert.Contains($"The capability '{id}' ({typeof(SurfacedCapability).FullName}) cannot be installed", message, $"{what}: and of which capability");
        }
    }

    /// <remarks>
    /// The platform checks a surface by reflection as it starts; the guard
    /// decides on what the compiler resolves, so what the surfaces of the
    /// platform's own capabilities and of a host's name must be what lambdas
    /// are compiled against.
    /// </remarks>
    [TestMethod]
    public async Task EverySurfaceResolvesToWhatLambdasCompileAgainst()
    {
        await using var fixture = await LambdaFixture.CreateWithAgentAsync(new FakeAgentProvider());

        var installed = fixture.Platform.Services.GetRequiredService<ICapabilityCatalog>().Installed;

        Assert.IsTrue(installed.Any(c => c.Id == CapabilityIds.Agent), "the agent is installed, so its surface is resolved too");

        var unresolved = CodeGuard.Unresolved([.. installed, new OrdersCapability().Build(null!)]);

        Assert.IsEmpty(unresolved, $"entries of surfaces that name nothing lambdas compile against: {string.Join(", ", unresolved)}");

        var connectivity = installed.Single(c => c.Id == CapabilityIds.Connectivity).Compilation.Surface;

        Assert.IsTrue(connectivity.Claims.Members.Count >= 15, $"connectivity claims DataSet XML-from-address and GenHTTP fetchers: {connectivity.Claims.Members.Count}");
        Assert.IsNotNull(connectivity.Chooses, "and says that the lambda chooses where it connects to");
    }

    private static SurfacedCapability Surfaced(IReadOnlyList<System.Reflection.Assembly> assemblies, CapabilitySurface surface)
        => new("surfaced", new CapabilityCompilation(assemblies, [], surface));

    private static IEnumerable<Exception> Chain(Exception exception)
    {
        for (Exception? current = exception; current != null; current = current.InnerException)
        {
            yield return current;
        }
    }

}
