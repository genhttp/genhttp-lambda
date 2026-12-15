using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Services.Deployment.Compilation;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// Whether the code of a lambda may connect to other servers - HttpClient,
/// sockets, WebSocket and mail clients, DNS, XML read from an address.
/// </summary>
/// <remarks>
/// Lambdas were used as proxies - an API of their own that fetched whatever
/// address it was given - so one that may not connect is compiled without the
/// means to: the assemblies of the framework that would are not handed to it,
/// and what would connect on its behalf is refused by the code guard. Nothing
/// is bound: it is only what the lambda is compiled with, so it is on as soon
/// as it is granted.
/// </remarks>
public sealed class ConnectivityCapability : ICapability
{
    private CapabilityCompilation? _compilation;

    #region Description

    public string Id => CapabilityIds.Connectivity;

    /// <remarks>
    /// A lambda in production connects, as it did in the premium tier: denied,
    /// code that connects in a lambda that already does would stop compiling.
    /// One in the sandbox asks; a system lambda connects, being the
    /// installation's own; a demo never does, since it teaches what anybody's
    /// lambda can do. The operator changes it per tier.
    /// </remarks>
    public CapabilityInfo Info { get; } = new(
        "Connectivity",
        "Connecting to other servers from the lambda's code - HttpClient, sockets, WebSocket and mail clients, DNS.",
        "Other services",
        "Your app talks to other services on the internet from its server, once whoever runs this site allowed it.",
        "Which servers or services the lambda connects to - their addresses or names - and what for.",
        BuiltIn: true,
        Defaults: new Dictionary<LambdaTier, CapabilityRule>
        {
            [LambdaTier.Sandbox] = CapabilityRule.Ask,
            [LambdaTier.Production] = CapabilityRule.Allow,
            [LambdaTier.System] = CapabilityRule.Allow,
            [LambdaTier.Demo] = CapabilityRule.Deny
        }
    );

    public CapabilityCompilation Compilation => _compilation ??= new([.. BuiltInAssemblies.Load(ReferenceProvider.NetworkAssemblies())], []);

    public CapabilityExport Export => CapabilityExport.None;

    public string Guide(CapabilityGuideContext context) => """
        Whether the code may connect to other servers: HttpClient, sockets, WebSocket and mail clients, DNS, XML from an address. Without it, such code does not compile (LAMBDA0003).

        - A public API that browsers may call - open data, weather, maps - is fetched with fetch() from the page: nothing to ask. Only where the server must make the call, request_capability 'connectivity' saying which servers and why, and deploy the code that connects once it is Active.
        - A lambda fetching whatever address it is handed - a proxy, a scraper - is declined and may be blocked.
        - Give every outgoing call a timeout.
        """;

    #endregion

    #region Binding

    public object? Bind(DataScope scope) => null;

    #endregion

}
