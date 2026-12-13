using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Services.Agents;

/// <remarks>
/// Read from the platform's records once a run ended - the lambda waits for
/// the operator's decision on a capability it asked for, its code reads a key
/// nobody entered - not from what the agent said.
/// </remarks>
[Summary("Something the app waits for after a run, and whom it waits for.")]
public sealed record RunBlocker(
    [Summary("Whom it waits for: `operator` or `owner`")]
    string Who,
    [Summary("What: `capability` (the operator's decision on one the run asked for) or `keys` (keys and passwords to enter)")]
    string What,
    [Summary("The names of the keys, for `keys`")]
    IReadOnlyList<string>? Names = null,
    [Summary("The id of the capability, for `capability`: `connectivity`, say, or one the installation adds")]
    string? Capability = null,
    [Summary("What the capability is called, for an owner who does not write code - for a page with no words of its own for it")]
    string? Name = null
);
