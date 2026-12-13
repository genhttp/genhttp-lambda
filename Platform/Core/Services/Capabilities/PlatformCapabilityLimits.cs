using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Services.Databases;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// The limits as a capability reads them: what the connections to a lambda's
/// database read, held in memory and read again once anything about the
/// lambda changed.
/// </summary>
public sealed class PlatformCapabilityLimits(IDatabaseVault databases) : ICapabilityLimits
{

    public ValueTask<LambdaTier> TierOfAsync(long lambdaId, CancellationToken cancellation = default) => databases.TierOfAsync(lambdaId);

    public ValueTask<long> DataBytesOfAsync(long lambdaId, CancellationToken cancellation = default) => databases.DataRoomFor(lambdaId, null)(cancellation);

}
