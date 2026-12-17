using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("What only the operator is shown of a problem: the servers and releases that saw it, and what became of it.")]
public sealed record AdminProblemTrail(
    [Summary("The servers that saw it, by name, the one that saw it last at the end - at most ten")]
    IReadOnlyList<string> Nodes,
    [Summary("The releases of the platform that saw it, the newest last - at most ten")]
    IReadOnlyList<string> Releases,
    [Summary("The newest release that saw it: while an installation is updated, only a server of this release or a newer one takes it for healed")]
    string NewestRelease,
    [Summary("When the operator dismissed it")]
    DateTime? Dismissed,
    [Summary("What the operator noted dismissing it")]
    string? DismissedNote,
    [Summary("When it was resolved")]
    DateTime? Resolved,
    [Summary("Why it was resolved: `healed` (it works again), `deployed` (another version went online), `offline` (the lambda was taken offline), `blocked`, `deleted`, `disabled` (usage reports were switched off) or `operator`")]
    string? Resolution,
    [Summary("What the operator noted resolving it")]
    string? ResolvedNote
);
