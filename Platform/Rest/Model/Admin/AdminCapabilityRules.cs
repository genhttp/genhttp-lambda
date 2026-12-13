using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("What the tiers allow of a capability, as the operator sets it.")]
public sealed record AdminCapabilityRules(
    [Summary("By the name of the tier - `Sandbox`, `Production`, `System`, `Demo` - `Allow`, `Ask` or `Deny`. A tier left out keeps its rule.")]
    Dictionary<string, string> Rules
);
