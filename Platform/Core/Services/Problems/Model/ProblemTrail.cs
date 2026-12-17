using GenHTTP.Lambda.Data.Entities;

namespace GenHTTP.Lambda.Services.Problems.Model;

/// <summary>
/// What only the operator is shown of a problem: the servers and releases
/// that saw it, and what became of it.
/// </summary>
/// <remarks>
/// Apart from the rest of a problem, so that what is said about a lambda can
/// be shown to its owner one day without any of this.
/// </remarks>
/// <param name="Nodes">The servers that saw it, by name, the one that saw it last at the end</param>
/// <param name="Releases">The releases of the platform that saw it, the newest last</param>
/// <param name="NewestRelease">The newest of them: a server of this release or a newer one takes the problem for healed</param>
/// <param name="Dismissed">When the operator dismissed it, if they did</param>
/// <param name="DismissedNote">What the operator noted dismissing it</param>
/// <param name="Resolved">When it was resolved, if it was</param>
/// <param name="Resolution">Why it was resolved</param>
/// <param name="ResolvedNote">What the operator noted resolving it</param>
public sealed record ProblemTrail(IReadOnlyList<string> Nodes, IReadOnlyList<string> Releases, string NewestRelease,
                                 DateTime? Dismissed, string? DismissedNote, DateTime? Resolved, ProblemResolution? Resolution, string? ResolvedNote);
