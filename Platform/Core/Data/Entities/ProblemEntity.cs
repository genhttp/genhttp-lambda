namespace GenHTTP.Lambda.Data.Entities;

/// <summary>
/// Something that keeps going wrong on the installation, for its operator:
/// what it is about, what was seen of it, and what became of it.
/// </summary>
/// <remarks>
/// One row for each time a problem was open, across every server of the
/// installation: they find it by its kind and subject while it is open or
/// dismissed, and only then - a resolved one is history and stays as it was
/// closed, and what breaks again is a row of its own. The database keeps it
/// to one active row (a unique index over the active ones), so two servers
/// noticing the same thing at once count it on one.
///
/// What it says about the lambda - its kind, the lambda, the version and the
/// details - is apart from what only the operator is shown: the servers and
/// releases that saw it and the notes taken in dismissing or resolving it.
/// Nothing in it is code, a value of a secret, a file's content or an
/// editor key.
/// </remarks>
public sealed class ProblemEntity
{

    public long Id { get; set; }

    public ProblemKind Kind { get; set; }

    /// <summary>
    /// What within its kind it is about, as the platform names it: a lambda's
    /// id and version, a demo, a job, a capability's data. Never shown as it is.
    /// </summary>
    public required string Subject { get; set; }

    public ProblemState State { get; set; }

    /// <summary>
    /// The lambda it is about, while there is one.
    /// </summary>
    /// <remarks>
    /// Not a reference: a problem outlives its lambda, which takes nothing of
    /// it along - it is let go of as the lambda is deleted, and the public
    /// key it had stays to read it by (<see cref="LambdaKey"/>).
    /// </remarks>
    public long? LambdaId { get; set; }

    /// <summary>
    /// The public key of the lambda as it was last seen, kept after it is gone.
    /// </summary>
    public string? LambdaKey { get; set; }

    /// <summary>
    /// The version of the lambda it is about, where it is about one.
    /// </summary>
    public int? Version { get; set; }

    /// <summary>
    /// What went wrong, in a line.
    /// </summary>
    public required string Summary { get; set; }

    /// <summary>
    /// What was last seen of it, as JSON: a message and the diagnostics of a
    /// build, each bounded.
    /// </summary>
    public string? Details { get; set; }

    public DateTime FirstSeen { get; set; }

    public DateTime LastSeen { get; set; }

    /// <summary>
    /// How often a server saw it - a build that failed, a job that failed
    /// once it had several times in a row.
    /// </summary>
    public long Occurrences { get; set; }

    /// <summary>
    /// The newest release of the platform that saw it: only a server of this
    /// release or a newer one takes it for healed.
    /// </summary>
    public required string NewestRelease { get; set; }

    /// <summary>
    /// The releases that saw it, newest last, as JSON - the operator's only.
    /// </summary>
    public required string Releases { get; set; }

    /// <summary>
    /// The servers that saw it, by name, the one that saw it last at the end,
    /// as JSON - the operator's only.
    /// </summary>
    public required string Nodes { get; set; }

    public DateTime? Dismissed { get; set; }

    public string? DismissedNote { get; set; }

    public DateTime? Resolved { get; set; }

    public ProblemResolution? Resolution { get; set; }

    public string? ResolvedNote { get; set; }

    /// <summary>
    /// Counts the writes to the row, so that two servers changing it at once
    /// do not undo each other's change: the second one reads it again.
    /// </summary>
    public long Revision { get; set; }

}
