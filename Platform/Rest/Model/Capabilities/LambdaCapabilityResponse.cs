using GenHTTP.Api.Content.Documentation;

using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Capabilities.Model;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("Where a capability stands for one lambda: whether it may use it, what was decided, what it would take otherwise, and what it holds.")]
public sealed record LambdaCapabilityResponse(
    [Summary("Its id: `database`, `workspace`, `secrets`, `connectivity`, or one the installation adds")]
    string Id,
    [Summary("What it is called")]
    string Name,
    [Summary("What it is, in a sentence")]
    string Summary,
    [Summary("What it is called for an owner who does not write code, where that differs")]
    string? SimpleName,
    [Summary("What it does, said for an owner who does not write code")]
    string? SimpleSummary,
    [Summary("Whether it is one of the platform's own, rather than one the installation adds")]
    bool BuiltIn,
    [Summary("Where it stands: `Active` (the lambda may use it, and has it), `Available` (it may, once switched on), `Requestable` (its tier lets its owner ask the operator), `Pending` (asked, and waiting), `Denied` (the operator declined it) or `Unavailable` (not offered to lambdas of its tier)")]
    string State,
    [Summary("What the lambda's tier allows of it while nothing was decided about the lambda: `Allow`, `Ask` or `Deny`")]
    string Rule,
    [Summary("Whether it keeps data, and is switched on and off")]
    bool Stateful,
    [Summary("Whether it is switched on, for one that keeps data. One switched on that the lambda may no longer use keeps what it holds, which its owner can still read and delete.")]
    bool? On,
    [Summary("What it holds, for one that keeps data - in the copy of the feature, where one was named; absent in a lambda's summary, which measures the data itself")]
    DataStoreResponse? Data,
    [Summary("What was decided about the lambda: `Requested`, `Allowed` or `Declined`; absent where nothing was")]
    string? Status,
    [Summary("Since when that stands")]
    DateTime? Changed,
    [Summary("What the owner said it is for, asking")]
    string? Purpose,
    [Summary("What the operator said deciding it, which the owner reads")]
    string? Note,
    [Summary("Where it is `Unavailable`: the tiers whose lambdas may have it or ask for it, which the operator assigns; empty where none does")]
    List<string> OfferedIn,
    [Summary("What to say asking for it - what the operator needs to know to decide")]
    string? RequestHint,
    [Summary("Whether the code uses it, as far as what is written tells: of the newest version - in a lambda's summary, of the version online or else the newest - or of the feature where one was named")]
    bool? Uses,
    [Summary("Today's UTC daily quota usage and allowance, for quota-governed capabilities such as `agent`")]
    CapabilityQuotaResponse? Quota = null,
    [Summary("Provider disclosure showing which agent system backs this capability and where task data is sent")]
    CapabilityDisclosureResponse? Disclosure = null,
    [Summary("What the lambda's code chooses of what it reaches through it - which servers it connects to, what it asks - whatever its request said; absent where what it reaches is fixed")]
    string? Chooses = null
)
{

    public static LambdaCapabilityResponse Of(CapabilityStanding standing)
        => new(standing.Capability, standing.Info.Name, standing.Info.Summary, standing.Info.SimpleName, standing.Info.SimpleSummary, standing.Info.BuiltIn,
               CapabilityStateNames.Name(standing.State), CapabilityRuleNames.Name(standing.Rule), standing.Stateful, standing.On,
               standing.Data != null ? DataStoreResponse.Of(standing.Data) : null, CapabilityGrantStatusNames.Name(standing.Status), standing.Changed,
               standing.Purpose, standing.Note, [.. standing.Elsewhere.Select(LambdaTierNames.Name)], standing.Info.RequestHint, standing.Uses,
               standing.Quota != null ? CapabilityQuotaResponse.Of(standing.Quota) : null,
               standing.Disclosure != null ? CapabilityDisclosureResponse.Of(standing.Disclosure) : null, standing.Chooses);

}
