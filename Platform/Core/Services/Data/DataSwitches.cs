using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Data;

using Microsoft.EntityFrameworkCore;

namespace GenHTTP.Lambda.Services.Data;

/// <summary>
/// Reads which kinds of data a lambda has, from the context of whoever asks.
/// </summary>
/// <remarks>
/// Asked whenever a lambda is looked up to be served, since whether its
/// workspace is on is compiled into it - so it is a lookup by key in the
/// context the caller already has open rather than a service with a
/// connection of its own.
/// </remarks>
internal static class DataSwitches
{

    /// <summary>
    /// Whether the lambda has the kind of data: as its owner switched it, or
    /// as the kind comes by default if they never did.
    /// </summary>
    public static async ValueTask<bool> IsEnabledAsync(LambdaDbContext database, long lambdaId, DataKind kind, CancellationToken cancellation = default)
    {
        var chosen = await database.CapabilityActivations.AsNoTracking()
                                   .Where(s => s.LambdaId == lambdaId && s.Capability == kind.Id)
                                   .Select(s => (bool?)s.Active)
                                   .FirstOrDefaultAsync(cancellation);

        return chosen ?? kind.Default;
    }

    /// <summary>
    /// How the lambda has each of the given capabilities keeping data.
    /// </summary>
    public static async ValueTask<IReadOnlyDictionary<string, DataSwitch>> ReadAsync(LambdaDbContext database, long lambdaId, IReadOnlyList<IStatefulCapability> kept,
                                                                                    CancellationToken cancellation = default)
    {
        var chosen = await database.CapabilityActivations.AsNoTracking()
                                   .Where(s => s.LambdaId == lambdaId)
                                   .ToDictionaryAsync(s => s.Capability, s => new DataSwitch(s.Active, s.Changed), cancellation);

        return kept.ToDictionary(k => k.Id, k => chosen.GetValueOrDefault(k.Id) ?? new DataSwitch(k.EnabledByDefault, null));
    }

}
