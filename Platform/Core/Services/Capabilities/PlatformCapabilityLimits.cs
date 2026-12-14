using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Services.Data;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// The limits as a capability reads them: what the lambda's database and
/// workspace read too, held in memory and read again once the lambda moved to
/// another tier or was given room of its own.
/// </summary>
public sealed class PlatformCapabilityLimits(IDataAllowance allowance) : ICapabilityLimits
{

    public ValueTask<LambdaTier> TierOfAsync(long lambdaId, CancellationToken cancellation = default) => allowance.TierOfAsync(lambdaId, cancellation);

    public ValueTask<long> DataBytesOfAsync(long lambdaId, CancellationToken cancellation = default) => allowance.BytesOfAsync(lambdaId, cancellation);

}
