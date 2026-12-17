using System.Net;
using System.Text;

using GenHTTP.Api.Protocol;

using GenHTTP.Lambda.Api.Logging;
using GenHTTP.Lambda.Infrastructure;

namespace GenHTTP.Lambda.Services.Diagnostics;

/// <summary>
/// The parts of a request worth keeping against every line it causes.
/// </summary>
/// <param name="Domain">
/// The host of a lambda the request was addressed to - its subdomain of the
/// hosting domain, or a domain of its own - or nothing for a request to the
/// platform, whose host is the same on every line and would say nothing.
/// </param>
/// <param name="Peer">
/// The address the connection came from, never a forwarded one - what a
/// change of a lambda is recorded against (see <c>EditorAddresses</c>). Kept
/// only where the addresses are, like <paramref name="Client"/>.
/// </param>
public sealed record CallerInfo(string? Client, string? Agent, string Method, string Path, string? Country = null, string? Place = null,
                                string? Domain = null, IPAddress? Peer = null)
{

    /// <summary>
    /// The header naming the program the caller uses.
    /// </summary>
    /// <remarks>
    /// Made once: a header asked for by a string has its name encoded anew
    /// on every request, and this is read off every request the server gets.
    /// </remarks>
    private static readonly ByteString UserAgent = new("User-Agent");

    /// <summary>
    /// The methods nearly every request is sent with, as the strings the log
    /// names them by.
    /// </summary>
    /// <remarks>
    /// Read off every request, and making a string of a method makes a new
    /// one each time.
    /// </remarks>
    private static readonly string[] Methods = ["GET", "POST", "HEAD", "PUT", "DELETE", "PATCH", "OPTIONS"];

    /// <summary>
    /// Who this is, as every event of the request names them - shared by all
    /// of them, and by the requests of the same visitor before (see
    /// <see cref="LogCallers"/>).
    /// </summary>
    public LogCaller Log { get => field ??= new(Client, Agent, Country, Place, Domain); private init; }

    /// <summary>
    /// Reads them off a request.
    /// </summary>

    /// <remarks>
    /// A forwarded address is recorded as what was claimed and what it arrived
    /// from, both, because the header is written by the sender: taking it at
    /// face value would let anyone put any address in this log, and ignoring
    /// it would name the proxy on every line of a proxied installation.
    /// </remarks>
    public static CallerInfo From(IRequest request, HeaderStrings strings, LogCallers callers, bool addresses, GeoTable? geo = null,
                                  GeoPlaces? places = null, string? domain = null)
    {
        var peer = Format(request.Client.Address);

        var claimed = First(request.Header.Headers.GetEntry(KnownHeaders.ForwardedFor)?.ToString());

        var address = claimed == null || claimed == peer ? peer : $"{claimed} via {peer}";

        // the country is placed whether or not the address is kept: it names
        // nobody, and the owner's analytics count visits by it
        var client = addresses ? address : null;

        // the same for every request a visitor sends, so shared by them
        var agent = strings.Of(request.Header.Headers.GetEntry(UserAgent), AgentOf);

        // looked up once here rather than per line, and the codes are
        // already shared by the table that produced them
        var country = geo?.CountryOf(address);

        // a town and a network, where a database has one
        var place = Empty(places?.Find(client)?.Describe());

        return new CallerInfo(client, agent, NameOf(request.Header.Method), request.Header.Path.ToString(), country, place,
                              // a host of a lambda, read off every request it serves
                              domain,
                              addresses ? request.Client.Address : null)
        {
            Log = callers.Of(client, agent, country, place, domain)
        };
    }

    private static string? AgentOf(ByteString sent) => Trim(sent.ToString(), 200);

    private static string NameOf(RequestMethod method)
    {
        var name = method.Bytes.Span;

        foreach (var known in Methods)
        {
            // exactly as sent, as ToString would have made it
            if (Ascii.Equals(name, known))
            {
                return known;
            }
        }

        return method.ToString();
    }

    private static string? Format(IPAddress? address)
    {
        if (address == null)
        {
            return null;
        }

        var text = address.ToString();

        // an IPv4 client reaching a dual stack socket arrives wearing a v6
        // mapping, which is the same address written in a way nobody searches
        // their logs for
        return text.StartsWith("::ffff:", StringComparison.Ordinal) ? text[7..] : text;
    }

    private static string? First(string? forwarded)
    {
        if (string.IsNullOrWhiteSpace(forwarded))
        {
            return null;
        }

        // the leftmost is the original client, the rest are the hops
        var cut = forwarded.IndexOf(',');

        return Trim(cut < 0 ? forwarded : forwarded[..cut], 60);
    }

    private static string? Empty(string? value) => string.IsNullOrEmpty(value) ? null : value;

    private static string? Trim(string? value, int most)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        value = value.Trim();

        return value.Length <= most ? value : value[..most];
    }

}
