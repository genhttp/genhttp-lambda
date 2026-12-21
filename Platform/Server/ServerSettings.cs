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
    /// HTTP/1.1 unless a host says otherwise. HTTP/2 was switched off twice on
    /// the io_uring engine - once its driver stopped writing at the window a
    /// client advertised, so Firefox never finished loading the editor, and
    /// again in September 2026 - and has had a stack of its own since
    /// (ioxide.http2, which GenHTTP 11.4 brings). The cloud serves it again
    /// first (<c>LAMBDA_HTTP_PROTOCOLS=Http1AndHttp2</c>); the default follows
    /// once it has served there.
    ///
    /// <c>All</c> adds HTTP/3, which the io_uring engine serves on the TLS port
    /// over UDP and the platform advertises (<see cref="AlternativeServiceConcern" />).
    /// It is not ready for browsers yet: on the ioxide GenHTTP 11.4 brings,
    /// Chromium's requests failed over it in a test, the server answering
    /// H3_ID_ERROR - ioxide #717, by which a PRIORITY_UPDATE closes the
    /// connection. And GenHTTP hands the platform no client address for an
    /// HTTP/3 request, so blocked addresses, the rate limit and the count of
    /// visitors do not see what comes over it. The cloud waits for both.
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
