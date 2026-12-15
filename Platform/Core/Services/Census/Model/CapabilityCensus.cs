using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Services.Census;

/// <summary>
/// How many lambdas have one capability, and how many ask for it.
/// </summary>
/// <remarks>
/// Counted off the records, the demos left out. Whether the code uses one is
/// not counted here: it is read off the code of each version, which is read
/// where one lambda is looked at - its page, the requests - rather than for
/// every lambda of the installation each time the panel asks.
/// </remarks>
[Summary("How many lambdas have one capability, the demos left out.")]
public sealed record CapabilityCensus(
    [Summary("The id of the capability")]
    string Id,
    [Summary("What it is called")]
    string Name,
    [Summary("Whether it is one of the platform's own")]
    bool BuiltIn,
    [Summary("Whether it keeps data, and is switched on and off")]
    bool Stateful,
    [Summary("How many may use it - by their tier's rule or the operator's decision")]
    int Granted,
    [Summary("Of those, how many have it: switched on, for one that keeps data; every one that may, for one that keeps none")]
    int Active,
    [Summary("How many keep data of it switched on although they may no longer use it - the owner's to delete")]
    int Kept,
    [Summary("How many asked for it and wait for a decision")]
    int Pending,
    [Summary("How many the operator declined it")]
    int Declined
);
