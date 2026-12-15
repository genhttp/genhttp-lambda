namespace GenHTTP.Lambda.Api.Capabilities;

/// <summary>
/// What a capability is called and does, for the people and agents who
/// decide about it, and what it allows by default.
/// </summary>
/// <remarks>
/// The names and summaries of the platform's own capabilities are translated
/// on the pages; those of a host's are shown as the host wrote them, the way
/// the options of an agent are.
/// </remarks>
/// <param name="Name">What developers and the operator call it - "Connectivity", "Orders in SAP"</param>
/// <param name="Summary">One sentence on what a lambda can do with it</param>
/// <param name="SimpleName">
/// What somebody who builds an app without writing code calls it, where that differs - "Other services"
/// </param>
/// <param name="SimpleSummary">What it lets their app do, in their words, where that differs from the summary</param>
/// <param name="RequestHint">
/// What whoever asks for it is to say, so the operator can decide - which servers and why, which business
/// process and how much of it. Shown where it is asked for, and to an agent writing the request.
/// </param>
/// <param name="BuiltIn">Whether the platform brings it: only the platform's own say so</param>
/// <param name="Defaults">
/// What each tier allows until the operator says otherwise. A tier not named denies it, so a capability that
/// names none is closed until the operator opens it.
/// </param>
public sealed record CapabilityInfo(
    string Name,
    string Summary,
    string? SimpleName = null,
    string? SimpleSummary = null,
    string? RequestHint = null,
    bool BuiltIn = false,
    IReadOnlyDictionary<LambdaTier, CapabilityRule>? Defaults = null
);
