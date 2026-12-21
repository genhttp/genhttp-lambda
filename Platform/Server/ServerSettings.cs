using System.Numerics;

using GenHTTP.Api.Infrastructure;

namespace GenHTTP.Lambda.Server;

/// <summary>
/// How a host serves the platform: the engine, the ports and the
/// certificates. None of it is the platform's concern - it answers the same
/// whatever it is served on.
/// </summary>
public sealed record ServerSettings
{

    /// <summary>
    /// The port the server listens on for plain HTTP.
    /// </summary>
    public ushort Port { get; init; } = 8080;

    /// <summary>
    /// The engine the root web server is hosted with.
    /// </summary>
    /// <remarks>
    /// GenHTTP's internal engine unless a host or <c>LAMBDA_ENGINE</c> says
    /// otherwise: it runs wherever .NET does, where io_uring is refused by
    /// most container runtimes and Kestrel needs ASP.NET Core.
    /// </remarks>
    public LambdaEngine Engine { get; init; } = LambdaEngine.Internal;

    /// <summary>
    /// Which HTTP versions a port answers on.
    /// </summary>
    /// <remarks>
    /// This was HTTP/1.1 only for a while: the ioxide engine's HTTP/2 driver
    /// stopped writing once it had filled the window the client advertised,
    /// so Firefox, which advertises a hundred and twenty eight kilobytes,
    /// never finished loading the editor. That was fixed in ioxide, and HTTP/2
    /// turned out to be buggy again afterwards, so it is HTTP/1.1 only once
    /// more.
    ///
    /// Set LAMBDA_HTTP_PROTOCOLS=Http1AndHttp2 to try HTTP/2 again without a
    /// release.
    /// </remarks>
    public HttpProtocols Protocols { get; init; } = HttpProtocols.Http1;

    /// <summary>
    /// How many reads of 32 KB each reactor of the io_uring engine shares
    /// between its connections.
    /// </summary>
    /// <remarks>
    /// The engine's own default is 4096 - 128 MB a reactor, and there is a
    /// reactor per core. The kernel takes them in turn, so over a day of
    /// traffic every one of them is written to and stays in memory: up to
    /// half a gigabyte on four cores, for reads of which a few are ever
    /// waiting at once. A request is read within a moment; what holds reads
    /// is a body read more slowly than it arrives, and such a connection
    /// stops receiving once 32 of its reads wait - its client is slowed down
    /// by TCP until they are read. Only many slow uploads at once use up a
    /// reactor's reads, and then the engine waits for them to come back
    /// rather than dropping anybody. A power of two.
    /// </remarks>
    public int ReceiveBuffers { get; init; } = 1024;

    /// <summary>
    /// The reads each reactor shares, as the io_uring engine is given them:
    /// rounded up to a power of two, which it requires.
    /// </summary>
    /// <remarks>
    /// The queue of reads a connection may have waiting is the engine's own.
    /// Until ioxide 0.37 (GenHTTP 11.4) the engine dropped a connection whose
    /// queue was full rather than slowing its client down, so the queue was
    /// made longer than a reactor's reads (LAMBDA_RECEIVE_QUEUE_ENTRIES, up to
    /// 0.18); now a connection stops receiving long before its queue is full,
    /// and 200 MB sent at the full speed of the loopback to a lambda reading
    /// ten megabytes a second went through with the engine's queue and 64
    /// reads a reactor.
    /// </remarks>
    public int Receiving() => (int)BitOperations.RoundUpToPowerOf2((uint)Math.Clamp(ReceiveBuffers, 64, 32768));

    /// <summary>
    /// The port the server offers TLS on. Zero leaves the secure endpoint off.
    /// </summary>
    public ushort SecurePort { get; init; }

    /// <summary>
    /// The certificate the TLS endpoint is secured with, either a PEM chain or
    /// a PKCS#12 archive.
    /// </summary>
    public string? CertificatePath { get; init; }

    /// <summary>
    /// The private key belonging to the certificate. Set for a PEM pair, left
    /// empty when the archive carries its own key.
    /// </summary>
    public string? CertificateKeyPath { get; init; }

    /// <summary>
    /// The password of the PKCS#12 archive, if it has one.
    /// </summary>
    public string? CertificatePassword { get; init; }

    /// <summary>
    /// A directory holding further certificates, one subdirectory per name,
    /// each with a <c>fullchain.pem</c> and a <c>privkey.pem</c> beside it.
    /// </summary>
    /// <remarks>
    /// The server answers to more than one hostname and a certificate names
    /// the hosts it is good for, so the one to present depends on the host the
    /// client asked for. The certificate above stays the default, used when a
    /// client sends no name or a name nothing here covers.
    /// </remarks>
    public string? CertificateDirectory { get; init; }

    /// <summary>
    /// The web root an ACME client writes its HTTP challenges into, such as
    /// the folder given to <c>certbot --webroot -w</c>.
    /// </summary>
    /// <remarks>
    /// Answered for every host the server receives, a lambda's own domain
    /// included, so a certificate can be issued for a name while the server
    /// keeps running. Left empty, challenges are not answered at all.
    /// </remarks>
    public string? AcmeDirectory { get; init; }

    /// <summary>
    /// Whether the server should offer a TLS endpoint next to the plain one.
    /// </summary>
    public bool Secure => SecurePort > 0 && !string.IsNullOrWhiteSpace(CertificatePath);

}
