namespace GenHTTP.Lambda.Data.Entities;

/// <summary>
/// Multi-host concurrency lease held while an app agent task is active for a lambda.
/// </summary>
/// <remarks>
/// Primary key on <see cref="LambdaId"/> enforces at most one active task per
/// lambda across all hosts sharing the platform database, while
/// <see cref="Expires"/> prevents a crashed host from leaving a slot wedged.
/// </remarks>
public sealed class AgentTaskSlotEntity
{

    public long LambdaId { get; set; }

    public required string TaskId { get; set; }

    public required string Owner { get; set; }

    public DateTime Started { get; set; }

    public DateTime Expires { get; set; }

    public LambdaEntity? Lambda { get; set; }

}
