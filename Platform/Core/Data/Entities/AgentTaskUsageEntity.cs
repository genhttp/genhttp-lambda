namespace GenHTTP.Lambda.Data.Entities;

/// <summary>
/// Aggregate UTC-day usage counters for app agent tasks of one lambda.
/// </summary>
/// <remarks>
/// Holds counts and total duration only — never prompts, system prompts,
/// attachments, or responses. Shared by the live lambda and any previews of
/// its features.
/// </remarks>
public sealed class AgentTaskUsageEntity
{

    public long LambdaId { get; set; }

    /// <summary>UTC calendar day as <c>yyyy-MM-dd</c>.</summary>
    public required string Day { get; set; }

    /// <summary>Reserved/spent queries counted against the daily quota.</summary>
    public int Used { get; set; }

    /// <summary>Tasks that completed successfully.</summary>
    public int Completed { get; set; }

    /// <summary>Tasks that ended in failure, decline, timeout, or cancellation after start.</summary>
    public int Failed { get; set; }

    /// <summary>Aggregate execution time in milliseconds across spent tasks.</summary>
    public long DurationMs { get; set; }

    public LambdaEntity? Lambda { get; set; }

}
