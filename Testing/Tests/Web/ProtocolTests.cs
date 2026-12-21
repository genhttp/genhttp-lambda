using System.Net;
using System.Net.Quic;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using GenHTTP.Api.Content;
using GenHTTP.Api.Infrastructure;
using GenHTTP.Api.Protocol;
using GenHTTP.Modules.IO;
using GenHTTP.Testing;

using GenHTTP.Lambda.Server;
using GenHTTP.Lambda.Tests.Infrastructure;

using Microsoft.Extensions.Logging.Abstractions;

using InternalEngine = GenHTTP.Engine.Internal.Host;
using IoxideEngine = GenHTTP.Engine.Ioxide.Host;

namespace GenHTTP.Lambda.Tests.Web;

/// <summary>
/// Which HTTP versions the server answers in, and that a browser is told
/// where HTTP/3 is - since it never starts with it.
/// </summary>
[TestClass]
public sealed class ProtocolTests
{

    /// <remarks>
    /// A browser connects over TCP and moves to QUIC only once a response
    /// points it there, which the io_uring engine does not do by itself.
    /// Linux only, where that engine runs; the request over HTTP/3 itself
    /// where .NET finds msquic.
    /// </remarks>
    [TestMethod]
    public async Task HttpThreeIsAdvertisedWhereItIsServedAndNowhereElse()
    {
        if (!OperatingSystem.IsLinux())
        {
            Assert.Inconclusive("The io_uring engine runs on Linux only.");
        }

        await using var fixture = await LambdaFixture.CreateAsync();

        var certificates = Path.Combine(fixture.Options.DataDirectory, "certificates");

        var (certificate, key) = WriteCertificate(certificates);

        await AllOnTheIoxideEngineAdvertisesItAsync(fixture, certificate, key);

        await WithoutHttpThreeNothingIsAdvertisedAsync(fixture, certificate, key);

        await TheInternalEngineAdvertisesNothingAsync(fixture, certificate, key);
    }

    private static async Task AllOnTheIoxideEngineAdvertisesItAsync(LambdaFixture fixture, string certificate, string key)
    {
        await using var server = await ServeAsync(fixture, LambdaEngine.Ioxide, HttpProtocols.All, certificate, key);

        var advertised = $"h3=\":{server.SecurePort}\"; ma=3600";

        foreach (var version in new[] { HttpVersion.Version11, HttpVersion.Version20 })
        {
            using var response = await server.GetAsync(version, secure: true);

            Assert.AreEqual(version, response.Version, $"answered in HTTP/{version} over TLS");
            Assert.AreEqual(advertised, AltSvc(response), $"HTTP/{version} over TLS points to QUIC on the same port");
        }

        using (var plain = await server.GetAsync(HttpVersion.Version11, secure: false))
        {
            Assert.IsNull(AltSvc(plain), "no QUIC behind the plain port: HTTP/3 needs TLS");
        }

        if (QuicConnection.IsSupported)
        {
            using var quic = await server.GetAsync(HttpVersion.Version30, secure: true);

            Assert.AreEqual(HttpVersion.Version30, quic.Version, "served over QUIC where advertised");
            Assert.AreEqual("served", await quic.Content.ReadAsStringAsync());
            Assert.IsNull(AltSvc(quic), "nothing to point to from HTTP/3 itself");
        }

        // last: the client follows what it is told, and these alternatives
        // lead nowhere
        using var own = await server.GetAsync(HttpVersion.Version20, secure: true, "/own");

        Assert.AreEqual(OwnAlternatives, AltSvc(own), "a response that names its alternatives keeps them");
    }

    private static async Task WithoutHttpThreeNothingIsAdvertisedAsync(LambdaFixture fixture, string certificate, string key)
    {
        await using var server = await ServeAsync(fixture, LambdaEngine.Ioxide, HttpProtocols.Http1AndHttp2, certificate, key);

        using var response = await server.GetAsync(HttpVersion.Version20, secure: true);

        Assert.AreEqual(HttpVersion.Version20, response.Version, "HTTP/2 over TLS, as the cloud serves it");
        Assert.IsNull(AltSvc(response), "HTTP/3 not served, so not advertised");
    }

    private static async Task TheInternalEngineAdvertisesNothingAsync(LambdaFixture fixture, string certificate, string key)
    {
        await using var server = await ServeAsync(fixture, LambdaEngine.Internal, HttpProtocols.All, certificate, key);

        using var response = await server.GetAsync(HttpVersion.Version11, secure: true);

        Assert.AreEqual("served", await response.Content.ReadAsStringAsync());
        Assert.IsNull(AltSvc(response), "the internal engine speaks HTTP/1.1 only, whatever is asked of it");
    }

    #region Helpers

    private const string OwnAlternatives = "h3=\":4433\"; ma=60";

    private static string? AltSvc(HttpResponseMessage response)
        => response.Headers.TryGetValues("Alt-Svc", out var values) ? string.Join(", ", values) : null;

    /// <summary>
    /// Serves through the server's own chain, bound the way it binds its
    /// ports: the plain one and the TLS one, with the same protocols.
    /// </summary>
    private static async Task<ServedProtocols> ServeAsync(LambdaFixture fixture, LambdaEngine engine, HttpProtocols protocols, string certificate, string key)
    {
        var settings = new ServerSettings
        {
            Engine = engine,
            Protocols = protocols,
            Port = (ushort)TestHost.NextPort(),
            SecurePort = (ushort)TestHost.NextPort(),
            CertificatePath = certificate,
            CertificateKeyPath = key
        };

        var handler = LambdaServer.Create(fixture.Platform)
                                  .Settings(settings)
                                  .Handler(new AnswerHandlerBuilder())
                                  .Build();

        var certificates = new CertificateLoader(settings, null, NullLogger<CertificateLoader>.Instance);

        var host = engine == LambdaEngine.Ioxide ? IoxideEngine.Create() : InternalEngine.Create();

        host.Handler(handler)
            .Bind(IPAddress.Loopback, settings.Port, protocols)
            .Bind(IPAddress.Loopback, settings.SecurePort, certificates, httpProtocols: protocols);

        await host.StartAsync();

        return new ServedProtocols(host, certificates, settings.Port, settings.SecurePort);
    }

    private static (string Certificate, string Key) WriteCertificate(string directory)
    {
        Directory.CreateDirectory(directory);

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256);

        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        request.CertificateExtensions.Add(names.Build());

        using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));

        var certificatePath = Path.Combine(directory, "fullchain.pem");
        var keyPath = Path.Combine(directory, "privkey.pem");

        File.WriteAllText(certificatePath, created.ExportCertificatePem());
        File.WriteAllText(keyPath, key.ExportPkcs8PrivateKeyPem());

        return (certificatePath, keyPath);
    }

    /// <summary>
    /// A server started for a scenario, and a client that asks it in exactly
    /// the version it is told to.
    /// </summary>
    private sealed class ServedProtocols(IServerHost host, CertificateLoader certificates, ushort port, ushort securePort) : IAsyncDisposable
    {
        private readonly HttpClient _client = new(new SocketsHttpHandler
        {
            SslOptions = new SslClientAuthenticationOptions { RemoteCertificateValidationCallback = (_, _, _, _) => true }
        });

        internal ushort SecurePort => securePort;

        internal async Task<HttpResponseMessage> GetAsync(Version version, bool secure, string path = "/")
        {
            // the address the ports are bound to: localhost is tried over IPv6
            // first, which QUIC takes for a host it cannot reach
            var address = secure ? $"https://127.0.0.1:{securePort}{path}" : $"http://127.0.0.1:{port}{path}";

            using var request = new HttpRequestMessage(HttpMethod.Get, address)
            {
                Version = version,
                VersionPolicy = HttpVersionPolicy.RequestVersionExact
            };

            var response = await _client.SendAsync(request);

            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, $"{address} over HTTP/{version}");

            return response;
        }

        public async ValueTask DisposeAsync()
        {
            _client.Dispose();

            await host.StopAsync();

            certificates.Dispose();
        }
    }

    #endregion

}

/// <summary>
/// Answers every path with a word, and <c>/own</c> with alternatives of its
/// own, as a lambda may.
/// </summary>
file sealed class AnswerHandler : IHandler
{
    public ValueTask PrepareAsync(IServer server) => ValueTask.CompletedTask;

    public ValueTask<IResponse?> HandleAsync(IRequest request)
    {
        var response = request.Respond()
                              .Content("served", ContentType.TextPlain);

        if (request.Header.Path.ToString() == "/own")
        {
            response.Header("Alt-Svc", "h3=\":4433\"; ma=60");
        }

        return new(response.Build());
    }
}

file sealed class AnswerHandlerBuilder : IHandlerBuilder
{
    public IHandler Build() => new AnswerHandler();
}
