using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Agents;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Data;

namespace GenHTTP.Lambda.Services.Capabilities.Model;

/// <summary>
/// Where one capability stands for one lambda: whether it may use it, what
/// was decided, what it would take otherwise, and - for one that keeps data -
/// whether it is switched on and what it holds.
/// </summary>
/// <remarks>
/// What its owner and an agent are told alike, each in their own words: the
/// editor draws it, <c>read_lambda</c> hands it over. Whether the lambda may
/// use it and whether it is switched on are two things - a grant taken away
/// leaves the data, which its owner can still read and delete.
/// </remarks>
/// <param name="Capability">The id of the capability</param>
/// <param name="Info">How it describes itself</param>
/// <param name="State">Where it stands</param>
/// <param name="Rule">What the lambda's tier allows while nothing was decided about it</param>
/// <param name="Stateful">Whether it keeps data, and is switched on and off</param>
/// <param name="On">Whether it is switched on, for one that keeps data</param>
/// <param name="Data">What it holds, for one that keeps data - where that was measured</param>
/// <param name="Status">What was decided about the lambda - asked, allowed, declined - or nothing</param>
/// <param name="Changed">Since when that stands</param>
/// <param name="Purpose">What its owner said it is for, asking</param>
/// <param name="Note">What the operator said, deciding</param>
/// <param name="Elsewhere">The tiers whose lambdas may use it or ask for it, where this one may not</param>
/// <param name="Uses">Whether the code it was asked about uses it, where code was given</param>
/// <param name="Quota">Today's UTC daily quota usage and allowance, for quota-governed capabilities such as <c>agent</c></param>
/// <param name="Disclosure">Provider disclosure (where prompts and attachments are sent), for <c>agent</c></param>
/// <param name="Chooses">What the lambda's code chooses of what it reaches through it, from its surface; nothing where that is fixed</param>
public sealed record CapabilityStanding(string Capability, CapabilityInfo Info, CapabilityState State, CapabilityRule Rule, bool Stateful, bool? On,
                                        DataStoreInfo? Data, CapabilityGrantStatus? Status, DateTime? Changed, string? Purpose, string? Note,
                                        IReadOnlyList<LambdaTier> Elsewhere, bool? Uses, CapabilityQuota? Quota = null, AgentDisclosure? Disclosure = null,
                                        string? Chooses = null)
{

    /// <summary>
    /// Whether the lambda may use it now.
    /// </summary>
    public bool Granted => State is CapabilityState.Active or CapabilityState.Available;

}
