using GenHTTP.Lambda.Data;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Meta;
using GenHTTP.Lambda.Services.Meta.Model;

using Microsoft.EntityFrameworkCore;

namespace GenHTTP.Lambda.Services.Connectivity;

/// <summary>
/// Where each lambda's connectivity stands: the capability
/// <c>connectivity</c>, as its owner asks and the operator decides.
/// </summary>
/// <remarks>
/// What was decided is kept as for every capability (<see cref="ICapabilityService"/>);
/// this tells it in the words of connecting, and adds what only connecting
/// has - whether the code of a lambda connects, read off its versions.
/// </remarks>
public sealed class ConnectivityService(IDbContextFactory<LambdaDbContext> databases, ICapabilityService capabilities, ILambdaVersioning versions)
    : IConnectivityService
{

    #region Owner

    public async ValueTask<ConnectivityInfo> GetAsync(string privateKey, CancellationToken cancellation = default)
        => ConnectivityInfo.Of(await capabilities.GetAsync(privateKey, CapabilityIds.Connectivity, cancellation));

    public async ValueTask<ConnectivityInfo> RequestAsync(string privateKey, string? purpose, VersionAuthor? author = null, CancellationToken cancellation = default)
    {
        if (string.IsNullOrWhiteSpace(purpose))
        {
            throw LambdaException.Invalid("Say what the lambda connects to and why - the addresses or services, and what for. The operator decides on that.");
        }

        return ConnectivityInfo.Of(await capabilities.RequestAsync(privateKey, CapabilityIds.Connectivity, purpose, author, cancellation));
    }

    public async ValueTask<ConnectivityInfo> WithdrawAsync(string privateKey, CancellationToken cancellation = default)
        => ConnectivityInfo.Of(await capabilities.WithdrawAsync(privateKey, CapabilityIds.Connectivity, cancellation));

    #endregion

    #region Operator

    public async ValueTask<ConnectivityInfo> DecideAsync(string privateKey, bool allow, string? note, CancellationToken cancellation = default)
        => ConnectivityInfo.Of(await capabilities.DecideAsync(privateKey, CapabilityIds.Connectivity, allow, note, cancellation));

    public async ValueTask<IReadOnlyList<ConnectivityListing>> ListAsync(CancellationToken cancellation = default)
    {
        var listed = await capabilities.ListAsync(CapabilityIds.Connectivity, cancellation);

        var ids = listed.Select(l => l.LambdaId).ToList();

        await using var database = await databases.CreateDbContextAsync(cancellation);

        var latest = await database.Deployments.AsNoTracking()
                                   .Where(d => ids.Contains(d.LambdaId))
                                   .GroupBy(d => d.LambdaId)
                                   .Select(g => new { LambdaId = g.Key, Version = g.Max(d => d.Version) })
                                   .ToDictionaryAsync(g => g.LambdaId, g => (int?)g.Version, cancellation);

        return [.. listed.Select(l => new ConnectivityListing(l.PublicKey, l.Tier, l.ActiveVersion, l.Blocked, ConnectivityInfo.Of(l.Grant),
                                                              Connects(l.LambdaId, l.ActiveVersion, latest.GetValueOrDefault(l.LambdaId))))];
    }

    public bool Connects(long lambdaId, int? live, int? latest)
    {
        // read off each version once and kept, since a version never changes
        return versions.GetFacts(lambdaId, live).UsesNetwork || (latest != live && versions.GetFacts(lambdaId, latest).UsesNetwork);
    }

    #endregion

}
