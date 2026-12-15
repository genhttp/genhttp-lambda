using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Data.Entities;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// Which lambdas hold a capability - may use it, have it, keep data of it
/// they may no longer use, ask for it, were declined it - counted off the
/// records alone.
/// </summary>
/// <remarks>
/// What the panel's census and the usage report both count, so the two read
/// a grant the same way: the operator's decision first, the tier's rule
/// where there is none; a capability keeping data as its owner switched it,
/// or as it comes where they never did and the lambda may use it
/// (<see cref="ICapabilityRules.IsOn"/>).
/// </remarks>
internal static class CapabilityHolders
{

    /// <summary>
    /// The lambdas holding one capability, by how.
    /// </summary>
    /// <param name="lambdas">The lambdas to count, by id and tier</param>
    /// <param name="decided">What was decided about their capabilities, by lambda and capability</param>
    /// <param name="switched">How their owners switched what keeps data, by lambda and capability</param>
    public static Holders Of(ICapability capability, ICapabilityRules rules, IEnumerable<(long Id, LambdaTier Tier)> lambdas,
                             IReadOnlyDictionary<(long, string), CapabilityGrantStatus> decided, IReadOnlyDictionary<(long, string), bool> switched)
    {
        var stateful = capability as IStatefulCapability;

        var holders = new Holders([], [], [], [], []);

        foreach (var (id, tier) in lambdas)
        {
            CapabilityGrantStatus? status = decided.TryGetValue((id, capability.Id), out var known) ? known : null;

            var on = stateful != null && rules.IsOn(capability.Id, tier, status, switched.TryGetValue((id, capability.Id), out var enabled) ? enabled : null);

            if (rules.Grants(capability.Id, tier, status))
            {
                holders.Granted.Add(id);

                if (stateful == null || on)
                {
                    holders.Active.Add(id);
                }
            }
            else if (on)
            {
                holders.Kept.Add(id);
            }

            if (status == CapabilityGrantStatus.Requested)
            {
                holders.Pending.Add(id);
            }
            else if (status == CapabilityGrantStatus.Declined)
            {
                holders.Declined.Add(id);
            }
        }

        return holders;
    }

    /// <param name="Granted">May use it: by their tier's rule or the operator's decision</param>
    /// <param name="Active">Of those, have it: switched on, for one keeping data</param>
    /// <param name="Kept">Keep data of it switched on although they may no longer use it</param>
    /// <param name="Pending">Asked for it, and wait</param>
    /// <param name="Declined">Were declined it</param>
    public sealed record Holders(HashSet<long> Granted, HashSet<long> Active, HashSet<long> Kept, HashSet<long> Pending, HashSet<long> Declined);

}
