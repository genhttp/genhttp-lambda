using System.Threading;
using System.Threading.Tasks;

namespace GenHTTP.Lambda.Capabilities;

/// <summary>
/// The keys and passwords a lambda reads - an API key, the password of a
/// service - which its owner enters, and nobody reads back. Named
/// <c>Secret</c> in its code: <c>await Secret.ReadAsync("STRIPE_KEY")</c>.
/// </summary>
/// <remarks>
/// Read on every call rather than kept: a value changed is what the next
/// call reads. Never written into the code, its resources or its log.
/// </remarks>
public interface ILambdaSecrets
{

    /// <summary>
    /// The value of a secret. Throws, saying how to set it, when there is
    /// none of that name.
    /// </summary>
    ValueTask<string> ReadAsync(string name, CancellationToken cancellation = default);

    /// <summary>Whether a secret of that name is set.</summary>
    ValueTask<bool> ExistsAsync(string name, CancellationToken cancellation = default);

    /// <summary>
    /// The value of a secret, read with a plain call - prefer <see cref="ReadAsync"/>.
    /// Throws, saying how to set it, when there is none of that name.
    /// </summary>
    string Read(string name);

    /// <summary>Whether a secret of that name is set, asked with a plain call - prefer <see cref="ExistsAsync"/>.</summary>
    bool Exists(string name);

}
