using GenHTTP.Api.Content.Documentation;

using GenHTTP.Lambda.Services.Capabilities;

namespace GenHTTP.Lambda.Services.Agents;

/// <remarks>
/// Facts rather than sentences, so the pages can say them in the visitor's or
/// the owner's language: the kind of step, what it was about, and - once it
/// is done - how it went. The platform records them itself from the calls
/// that carry the run's credential, whatever the agent behind it; what the
/// agent did beyond the platform the integration tells in a set of kinds of
/// its own (<c>web</c>, <c>search</c>, <c>other</c>). The only prose is what
/// the agent itself said between steps, which it writes in the person's
/// language.
/// </remarks>
[Summary("One thing the agent did while building or changing a lambda.")]
[Remarks("A fact rather than a sentence, so a page can say it in its own language. The only prose is what the agent itself said between steps (`say`).")]
public sealed record AgentStep(
    [Summary("Seconds into the run")]
    int At,
    [Summary("What it did: `say`, `guide`, `demos`, `read`, `logs`, `create`, `write`, `check`, `deploy`, `upload`, `delete`, `list`, `feature` (started one), `update` (changed a feature's notes or base), `merge`, `discard` (deleted a feature), `data` (switched a kind of data on), `records` (read the database), `secrets` (listed the secrets), `capability` (asked the operator for a capability, named in `data`), `analytics` (read who visits, or switched counting on), `source` (published the source code, or read whether it is), `showcase` (listed the app in the showcase, or took it out), `attachment` (read a file the person attached), `file` (handed the person a file), `web` (read a page of a site), `search` (searched the web), `operator` (used a tool of the operator's, named in `tool` - in a run of the operator's alone) or `other`")]
    string Kind,
    [Summary("What the agent said, for a step of kind `say`")]
    string? Text = null,
    [Summary("The tool, for a step of kind `other` or `operator`, as the agent names it")]
    string? Tool = null,
    [Summary("The files written or read - or, for `attachment` and `file`, the file by its name")]
    IReadOnlyList<string>? Files = null,
    [Summary("The files a write removed")]
    IReadOnlyList<string>? Removed = null,
    [Summary("Whether a write replaced every file rather than some")]
    bool? Whole = null,
    [Summary("The workspace path of an upload or a removal")]
    string? Path = null,
    [Summary("Whether the tool has answered")]
    bool? Done = null,
    [Summary("The version read, saved, merged into, put online, or made a feature's base")]
    int? Version = null,
    [Summary("Whether a write or a deployment went online - at the preview address, for a feature")]
    bool? Online = null,
    [Summary("How many errors the compiler found")]
    int? Errors = null,
    [Summary("How many errors the log holds")]
    int? Problems = null,
    [Summary("Why the platform refused the step, in its words")]
    string? Problem = null,
    [Summary("The name of the feature the step was about")]
    string? Feature = null,
    [Summary("Whether the step was about a feature rather than the lambda itself")]
    bool? Preview = null,
    [Summary("The capability a step of kind `data` switched on or one of kind `capability` asked for, by its id: `database`, `secrets`, `workspace`, `connectivity` or one of the installation's own - for one of kind `operator`, what it was about besides a lambda: `#12` for a problem, a tier, a file's name")]
    string? Data = null,
    [Summary("The site a step of kind `web` read a page of, by its host name without `www.` - never the rest of the address")]
    string? Site = null,
    [Summary("In a run of the operator's: the public key of the lambda the step was about, as the platform resolved it from what the call named")]
    string? Lambda = null
)
{

    /// <summary>
    /// Asking the operator for a capability, as a step, naming the
    /// capability by its id.
    /// </summary>
    /// <remarks>
    /// The pages say a built-in in their own words and any other by the name
    /// the installation gives it. Runs recorded before there were
    /// capabilities have a step of kind <c>connectivity</c> instead, which
    /// the pages still read.
    /// </remarks>
    public static AgentStep Requested(string? capability, bool? done = null)
        => new(0, "capability", Done: done, Data: capability is null ? null : CapabilityIds.Of(capability));

}
