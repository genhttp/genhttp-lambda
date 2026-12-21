using GenHTTP.Api.Content;
using GenHTTP.Api.Infrastructure;
using GenHTTP.Api.Protocol;

namespace GenHTTP.Lambda.Server;

/// <summary>
/// Tells a client that came over TCP that the port answers HTTP/3 as well,
/// with an <c>Alt-Svc</c> header, so that a browser moves to QUIC.
/// </summary>
/// <remarks>
/// A browser never starts with QUIC: it connects over TCP and moves once a
/// response points it there. Kestrel says so by itself; GenHTTP's io_uring
/// engine serves HTTP/3 without saying so, so the platform does - and only
/// in front of that engine, since the internal one would be advertising a
/// protocol it does not speak.
///
/// The port is the TLS port: QUIC listens on the same number, so TCP and UDP
/// are published under one number. An hour rather than
/// the usual day: where HTTP/3 is switched off again, browsers try a port that
/// no longer answers for at most that long, over TCP in the meantime.
///
/// A response that already names its alternatives - a lambda's own - keeps
/// them.
/// </remarks>
public sealed class AlternativeServiceConcern(IHandler content, ushort port) : IConcern
{
    private static readonly ByteString Header = new("Alt-Svc");

    private readonly ByteString _advertised = new($"h3=\":{port}\"; ma=3600");

    #region Get-/Setters

    public IHandler Content => content;

    #endregion

    #region Functionality

    public ValueTask PrepareAsync(IServer server) => content.PrepareAsync(server);

    public async ValueTask<IResponse?> HandleAsync(IRequest request)
    {
        var response = await content.HandleAsync(request);

        var endPoint = request.EndPoint;

        if (response is not null
            && endPoint.Secure
            && endPoint.Protocols.HasFlag(HttpProtocols.Http3)
            && request.Header.Protocol != HttpProtocol.Http3
            && response.Headers.GetEntry(Header) is null)
        {
            response.Rebuild().Header(Header, _advertised);
        }

        return response;
    }

    #endregion

}
