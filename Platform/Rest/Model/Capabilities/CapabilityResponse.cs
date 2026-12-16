using GenHTTP.Api.Content.Documentation;

using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Capabilities.Model;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("A capability as the installation offers it: what it is, and what each tier allows of it.")]
public sealed record CapabilityResponse(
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
    [Summary("What to say asking for it - what the operator needs to know to decide")]
    string? RequestHint,
    [Summary("Whether it is one of the platform's own, rather than one the installation adds")]
    bool BuiltIn,
    [Summary("Whether it keeps data, and is switched on and off - switching off deletes what it holds")]
    bool Stateful,
    [Summary("Whether a lambda has it switched on until its owner decides, for one that keeps data")]
    bool? EnabledByDefault,
    [Summary("What each tier whose lambdas have owners allows of it while nothing was decided about a lambda: `Allow`, `Ask` (its owner asks the operator) or `Deny`, by tier")]
    Dictionary<string, string> Tiers,
    [Summary("What it offers and how a lambda uses it, in Markdown - where one capability was read")]
    string? Guide,
    [Summary("What a lambda that may use it chooses of what it reaches through it - which servers it connects to, what it asks - for whoever decides whether it may; absent where what it reaches is fixed")]
    string? Chooses
)
{

    public static CapabilityResponse Of(CapabilityDescription capability)
        => new(capability.Capability, capability.Info.Name, capability.Info.Summary, capability.Info.SimpleName, capability.Info.SimpleSummary,
               capability.Info.RequestHint, capability.Info.BuiltIn, capability.Stateful, capability.EnabledByDefault,
               capability.Rules.ToDictionary(r => LambdaTierNames.Name(r.Key), r => CapabilityRuleNames.Name(r.Value)), capability.Guide, capability.Chooses);

}
