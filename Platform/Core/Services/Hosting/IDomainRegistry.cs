using GenHTTP.Api.Protocol;

namespace GenHTTP.Lambda.Services.Hosting;

/// <summary>
/// The hosts being served on behalf of a lambda, and the lambda each is
/// served by.
/// </summary>
public interface IDomainRegistry
{

    /// <summary>
    /// How many domains of their own are being served.
    /// </summary>
    int Count { get; }

    /// <summary>
    /// What a host belongs to: a lambda's domain, www in front of one, a
    /// subdomain of the hosting domain, that domain itself or nobody here -
    /// or nothing, for the platform.
    /// </summary>
    /// <param name="host">A host in its normalized form, see <see cref="DomainNames.Normalize(string)"/></param>
    LambdaHost? Find(string host);

    /// <summary>
    /// What the host a request was sent to belongs to, as <see cref="Find(string)"/>
    /// - read off its Host header as it was sent.
    /// </summary>
    /// <remarks>
    /// Asked for every request: the host it names is made a string once for
    /// all the requests that send the same, not once for each.
    /// </remarks>
    /// <param name="header">The Host header of the request, if it sent one</param>
    LambdaHost? Find(ByteString? header);

    /// <summary>
    /// The domain the lambda with this key is served at, if it is served at one.
    /// </summary>
    string? DomainOf(string publicKey);

    /// <summary>
    /// Reads the served domains again, after anything that changes a domain,
    /// a tier or the key of a lambda.
    /// </summary>
    ValueTask ReloadAsync();

}
