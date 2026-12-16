using GenHTTP.Lambda.Services.Deployment.Model;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GenHTTP.Lambda.Services.Deployment.Compilation;

/// <summary>
/// The rules of the code guard about connecting to other servers, which a
/// lambda does only where its connectivity says it may.
/// </summary>
/// <remarks>
/// Whether a lambda may connect to other servers is its connectivity, which its
/// tier includes or the operator allowed. Without it, the assemblies that
/// connect are not handed to the compiler at all (see
/// <see cref="ReferenceProvider"/>), which is what holds; the names and
/// namespaces refused here - as what is written is read, by
/// <see cref="SyntaxGuard"/> - are what makes the refusal say why and what to
/// do, rather than that a type could not be found. What connects in the
/// assemblies every lambda is handed - a mail client, XML loaded from an
/// address, the keys of a token's issuer - the connectivity capability
/// claims, and <see cref="SurfaceGuard"/> refuses as resolved.
/// </remarks>
internal static class ConnectivityGuard
{

    /// <summary>
    /// The namespaces that are nothing but connecting to other servers, refused
    /// in a lambda that may not.
    /// </summary>
    /// <remarks>
    /// Not System.Net.Sockets or System.Net.Mail as a whole: an address family
    /// and a mail address are in them, which have nothing to connect with.
    /// </remarks>
    private static readonly HashSet<string> Namespaces = new(StringComparer.Ordinal)
    {
        "System.Net.Http",
        "System.Net.Quic",
        "System.Net.NetworkInformation",
        "System.IO.Pipes"
    };

    /// <summary>
    /// The types that connect to other servers, refused as names in a lambda
    /// that may not.
    /// </summary>
    /// <remarks>
    /// As types only: the same name read off an object - a connection's
    /// <c>Ping()</c>, a request's <c>Socket</c> - is whatever that object
    /// calls it, and where it is one of these the compiler refuses it anyway,
    /// since the assembly behind it is not referenced.
    /// </remarks>
    private static readonly HashSet<string> Names = new(StringComparer.Ordinal)
    {
        "HttpClient", "HttpClientHandler", "SocketsHttpHandler", "HttpMessageHandler", "HttpMessageInvoker", "DelegatingHandler",
        "HttpRequestMessage", "HttpResponseMessage", "IHttpClientFactory",
        "WebRequest", "HttpWebRequest", "FtpWebRequest", "WebClient",
        "Socket", "TcpClient", "TcpListener", "UdpClient", "NetworkStream", "ClientWebSocket", "QuicConnection", "QuicListener",
        "Dns", "Ping", "NetworkInterface", "SmtpClient",
        "NamedPipeClientStream", "NamedPipeServerStream", "AnonymousPipeClientStream", "AnonymousPipeServerStream",
        "XmlUrlResolver", "XmlSecureResolver"
    };

    /// <summary>
    /// What a lambda that may not connect to other servers is told, after
    /// what it reached for.
    /// </summary>
    internal const string Message =
        "which this lambda may not do. Its owner can ask for that - request_capability 'connectivity', PUT /api/v1/lambdas/{privateKey}/capabilities/connectivity/request " +
        "or in the editor - saying what it connects to and why, and the operator of the installation decides; a lambda whose tier connects by default - production, usually - may. " +
        "A public API that browsers may call can be called from the lambda's page instead (platform_guide, connectivity).";

    /// <summary>
    /// The id of a refusal for want of connectivity, so the editor and an agent can
    /// tell it from the rest.
    /// </summary>
    internal const string Id = "LAMBDA0003";

    #region Functionality

    /// <summary>
    /// Whether a name is one of the types that connect to other servers.
    /// </summary>
    internal static bool IsConnecting(string name) => Names.Contains(name);

    /// <summary>
    /// Whether a name written out in full goes on to a type that is refused by
    /// its own name - <c>System.Net.Http.HttpClient</c> - which says it once.
    /// </summary>
    internal static bool NamesConnecting(string name) => name.Split('.').Any(Names.Contains);

    /// <summary>
    /// The namespace that connects to other servers a name is in or starts
    /// with, if it is one.
    /// </summary>
    internal static string? NamespaceOf(string name)
        => Namespaces.FirstOrDefault(e => name.Equals(e, StringComparison.Ordinal) || name.StartsWith(e + ".", StringComparison.Ordinal));


    /// <summary>
    /// Whether the code reaches for what connects to other servers, as far as
    /// what is written tells - for the overview of a version, not a check.
    /// </summary>
    /// <remarks>
    /// The names and namespaces <see cref="SyntaxGuard.Inspect"/> refuses where a lambda
    /// may not connect, read the same way: in what is written, the names a
    /// lambda declares for itself left alone, a comment or a string ignored.
    /// </remarks>
    internal static bool Connects(IEnumerable<SyntaxNode> roots)
    {
        var all = roots.ToList();

        var declared = new HashSet<string>(StringComparer.Ordinal);

        foreach (var root in all)
        {
            declared.UnionWith(SyntaxGuard.Declared(root));
        }

        return all.Any(root => SyntaxGuard.Inspect(root, declared, connectivity: false).Any(f => f.Id == Id));
    }

    /// <summary>
    /// Whether the code of a version reaches for what connects to other
    /// servers - lambda.cs read as the script it is, the other C# files as the
    /// types they hold, the rest of the files not at all.
    /// </summary>
    internal static bool Connects(IEnumerable<LambdaFile> files)
    {
        var compiled = files.Where(f => f.IsCompiled).ToList();

        return compiled.Count > 0
            && Connects(compiled.Select((f, i) => (i == 0 ? SourceBuilder.ParseSnippet(f.Code) : SourceBuilder.ParseFile(f.Code, f.Name)).GetRoot()));
    }

    #endregion

}
