using System.Reflection;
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

    public CapabilityCompilation Compilation => _compilation ??= Compile();

    public CapabilityExport Export => CapabilityExport.None;

    public string Guide(CapabilityGuideContext context) => """
        Whether the code may connect to other servers: HttpClient, sockets, WebSocket and mail clients, DNS, XML from an address. Without it, such code does not compile (LAMBDA0003).

        - A public API that browsers may call - open data, weather, maps - is fetched with fetch() from the page: nothing to ask. Only where the server must make the call, request_capability 'connectivity' saying which servers and why, and deploy the code that connects once it is Active.
        - A lambda fetching whatever address it is handed - a proxy, a scraper - is declined and may be blocked.
        - Give every outgoing call a timeout.
        """;

    #endregion

    #region Surface

    /// <remarks>
    /// What connects is in two places. The assemblies of .NET that do nothing
    /// else are withheld from a lambda that may not connect, and offered
    /// whole to one that may - but for pipes and what describes the machine's
    /// own network, which reach the host, not other servers. The rest is in
    /// assemblies every lambda is handed for what else is in them, and claimed:
    /// the mail client, the resolvers of XML, GenHTTP's resources fetched from
    /// an address and the keys of a token's issuer, and every way of reading
    /// XML or a data set that takes an address, which may be another server's.
    /// What the platform refuses inside them - a socket of the process, a
    /// listener, a mail client writing files - it refuses where a lambda may
    /// connect too.
    /// </remarks>
    private static CapabilityCompilation Compile()
    {
        var assemblies = BuiltInAssemblies.Load(ReferenceProvider.NetworkAssemblies()).ToList();

        var offered = assemblies.Where(a => a.GetName().Name is not ("System.IO.Pipes" or "System.Net.NetworkInformation")).ToList();

        // obsolete, and fetching all the same
#pragma warning disable SYSLIB0047
        var secure = typeof(System.Xml.XmlSecureResolver);
#pragma warning restore SYSLIB0047

        var claims = new CapabilityClaim([],
                                         [typeof(System.Net.Mail.SmtpClient), typeof(System.Xml.XmlUrlResolver), secure,
                                          typeof(GenHTTP.Modules.IO.Web.WebResource), typeof(GenHTTP.Modules.IO.Web.WebResourceBuilder)],
                                         [.. typeof(GenHTTP.Modules.IO.Resource).GetMethods().Where(m => m.Name == "FromWeb"),
                                          .. typeof(GenHTTP.Modules.Authentication.Bearer.BearerAuthenticationConcernBuilder).GetMethods().Where(m => m.Name == "Issuer"),
                                          .. Addressed(typeof(System.Xml.XmlReader).Assembly, typeof(System.Xml.Linq.XDocument).Assembly, typeof(System.Data.DataSet).Assembly)]);

        var surface = new CapabilitySurface(offered, [], [], claims, [],
                                            "which servers it connects to and what it sends them - any address it names, or a visitor gives it");

        return new CapabilityCompilation(assemblies, [], surface);
    }

    /// <summary>
    /// The constructors and methods of XML and data sets that read what an
    /// address names - <c>XmlReader.Create(string inputUri)</c>,
    /// <c>XDocument.Load(string uri)</c>, <c>DataSet.ReadXml(string fileName)</c>.
    /// </summary>
    /// <remarks>
    /// A file name is read as an address as well, an address of another
    /// server included; a base address only resolves one that is relative,
    /// and a namespace is never fetched.
    /// </remarks>
    private static IEnumerable<MemberInfo> Addressed(params Assembly[] assemblies)
    {
        const BindingFlags declared = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        foreach (var type in assemblies.SelectMany(a => a.GetExportedTypes()))
        {
            if (type.Namespace is not { } space || !(space.StartsWith("System.Xml", StringComparison.Ordinal) || space == "System.Data"))
            {
                continue;
            }

            foreach (var member in type.GetMethods(declared).Cast<MethodBase>().Concat(type.GetConstructors(declared)))
            {
                if (member.GetParameters().Any(p => p.ParameterType == typeof(string) && p.Name is { } name && IsAddress(name)))
                {
                    yield return member;
                }
            }
        }

        static bool IsAddress(string parameter)
            => (parameter.Contains("uri", StringComparison.OrdinalIgnoreCase)
             || parameter.Contains("url", StringComparison.OrdinalIgnoreCase)
             || parameter.Equals("filename", StringComparison.OrdinalIgnoreCase))
            && !parameter.StartsWith("base", StringComparison.OrdinalIgnoreCase)
            && !parameter.Contains("namespace", StringComparison.OrdinalIgnoreCase);
    }

    #endregion

    #region Binding

    public object? Bind(DataScope scope) => null;

    #endregion

}
