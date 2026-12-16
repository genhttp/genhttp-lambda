using GenHTTP.Api.Content.Documentation;

using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Capabilities.Model;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("A lambda's request for a capability, or what the operator decided about one.")]
public sealed record AdminCapabilityRequest(
    [Summary("The public key of the lambda")]
    string PublicKey,
    [Summary("Its tier")]
    string Tier,
    [Summary("The version it has online; absent while it is offline")]
    int? ActiveVersion,
    [Summary("Since when it is blocked; absent while it is not")]
    DateTime? Blocked,
    [Summary("The id of the capability")]
    string Capability,
    [Summary("What the capability is called")]
    string Name,
    [Summary("Whether it keeps data - which allowing it may give room to (`dataBytes` of the decision)")]
    bool Stateful,
    [Summary("`Requested`, `Allowed` or `Declined`")]
    string Status,
    [Summary("Whether the lambda may use it now")]
    bool Granted,
    [Summary("What its tier allows of it while nothing was decided: `Allow`, `Ask` or `Deny`")]
    string Rule,
    [Summary("Since when that stands")]
    DateTime? Changed,
    [Summary("What the owner said it is for, asking - absent where the operator decided without being asked")]
    string? Purpose,
    [Summary("What the operator said, deciding")]
    string? Note,
    [Summary("Whether the code of its version online, or of its newest, uses the capability - as far as what is written tells")]
    bool Uses,
    [Summary("What the lambda's code chooses through it once allowed, whatever its request says - which servers it connects to, for connectivity; absent where it chooses nothing")]
    string? Chooses
)
{

    public static AdminCapabilityRequest Of(CapabilityGrantListing listing)
        => new(listing.PublicKey, listing.Tier, listing.ActiveVersion, listing.Blocked, listing.Grant.Capability, listing.Info.Name,
               listing.Stateful, CapabilityGrantStatusNames.Name(listing.Grant.Status)!, listing.Grant.Granted, CapabilityRuleNames.Name(listing.Grant.Rule),
               listing.Grant.Changed, listing.Grant.Purpose, listing.Grant.Note, listing.Uses, listing.Chooses);

}
