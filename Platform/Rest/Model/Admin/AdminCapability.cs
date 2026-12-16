using GenHTTP.Api.Content.Documentation;

using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Capabilities.Model;
using GenHTTP.Lambda.Services.Census;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("A capability as the operator sets it up: what it is, what each tier allows of it, and how many lambdas have it.")]
public sealed record AdminCapability(
    [Summary("Its id: `database`, `workspace`, `secrets`, `connectivity`, or one the installation adds")]
    string Id,
    [Summary("What it is called")]
    string Name,
    [Summary("What it is, in a sentence")]
    string Summary,
    [Summary("What it says to tell the operator, asking for it")]
    string? RequestHint,
    [Summary("Whether it is one of the platform's own, rather than one the installation adds")]
    bool BuiltIn,
    [Summary("Whether it keeps data, and is switched on and off")]
    bool Stateful,
    [Summary("Whether one keeping data is on until its owner decides")]
    bool? EnabledByDefault,
    [Summary("What each tier allows of it while nothing was decided about a lambda, by the tier's name: `Allow`, `Ask` (its owner asks the operator) or `Deny`")]
    Dictionary<string, string> Rules,
    [Summary("The tiers whose lambdas have an owner who could ask - the only ones where its rule may be `Ask`")]
    List<string> Askable,
    [Summary("Whether the operator saved its rules, rather than leaving them as the platform or the installation's host set them")]
    bool Saved,
    [Summary("Whether some tier allows it or lets its lambdas ask. One no tier offers is disabled: agents are not told about it, and owners not offered it.")]
    bool Offered,
    [Summary("How many lambdas have it and ask for it, the demos left out")]
    CapabilityCensus? Counted,
    [Summary("What a lambda that may use it chooses of what it reaches through it - which servers it connects to, what it asks - whatever its request says; absent where what it reaches is fixed")]
    string? Chooses
)
{

    public static AdminCapability Of(CapabilitySetting setting, CapabilityCensus? counted)
        => new(setting.Id, setting.Info.Name, setting.Info.Summary, setting.Info.RequestHint, setting.BuiltIn, setting.Stateful, setting.EnabledByDefault,
               setting.Rules.ToDictionary(r => LambdaTierNames.Name(r.Key), r => CapabilityRuleNames.Name(r.Value)),
               [.. setting.Askable.Select(LambdaTierNames.Name)], setting.Saved, setting.Offered, counted, setting.Chooses);

}
