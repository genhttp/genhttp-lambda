using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Meta.Model;

namespace GenHTTP.Lambda.Services.Meta;

/// <summary>
/// Where a lambda answers and on what terms: its public key, its domain, and
/// the tier that decides what it may have.
/// </summary>
public interface ILambdaHosting
{

    /// <summary>
    /// Tells whether a public key could be claimed, and whether a lambda is
    /// already answering there.
    /// </summary>
    ValueTask<KeyStatus> DescribeKeyAsync(string? publicKey, CancellationToken cancellation = default);

    /// <summary>
    /// Moves the lambda to another public key.
    /// </summary>
    ValueTask<LambdaInfo> ChangeKeyAsync(string privateKey, string? publicKey, CancellationToken cancellation = default);

    /// <summary>
    /// Sets the domain the lambda answers at, or removes it when nothing is given.
    /// </summary>
    /// <remarks>
    /// Only a lambda in a tier with domains of its own may be given one. Removing one is always allowed,
    /// so a lambda that dropped out of the tier can still let go of it.
    /// </remarks>
    ValueTask<LambdaInfo> ChangeDomainAsync(string privateKey, string? domain, CancellationToken cancellation = default);

    /// <summary>
    /// Moves the lambda to another tier. Only ever done by an administrator.
    /// </summary>
    ValueTask<LambdaInfo> ChangeTierAsync(string privateKey, LambdaTier tier, CancellationToken cancellation = default);

    /// <summary>
    /// Gives the lambda's data - its database and its workspace together -
    /// other room than its tier does, or, with nothing, the tier's again.
    /// Only ever done by an administrator.
    /// </summary>
    /// <remarks>
    /// Holds from the next connection and the next write on. Less room than
    /// the data takes deletes nothing: what is there stays and can be read,
    /// and only what is written next is held to it.
    /// </remarks>
    ValueTask<LambdaInfo> ChangeDataLimitAsync(string privateKey, long? bytes, CancellationToken cancellation = default);

    /// <summary>
    /// Sets a per-lambda daily query allowance override for the built-in <c>agent</c>
    /// capability (<c>0</c> disallows queries), or clears it with <c>null</c> to
    /// inherit the tier's limit. Only ever done by an administrator.
    /// </summary>
    ValueTask<LambdaInfo> ChangeAgentLimitAsync(string privateKey, int? queriesPerDay, CancellationToken cancellation = default);

}
