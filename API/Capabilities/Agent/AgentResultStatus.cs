namespace GenHTTP.Lambda.Capabilities.Agent;

/// <summary>
/// Outcome of an <see cref="ILambdaAgent"/> task call.
/// </summary>
public enum AgentResultStatus
{

    /// <summary>The task completed successfully.</summary>
    Completed,

    /// <summary>The agent declined the request for safety or policy reasons.</summary>
    Declined,

    /// <summary>The task exceeded its time or turn limit.</summary>
    TimedOut,

    /// <summary>The lambda exhausted its daily agent query allowance.</summary>
    QuotaExceeded,

    /// <summary>The runner queue was full or another task is already active for this lambda.</summary>
    Busy,

    /// <summary>The agent integration is unreachable, misconfigured, sign-in failed, or the lambda's grant was revoked.</summary>
    Unavailable,

    /// <summary>The caller's cancellation token fired or the platform is shutting down.</summary>
    Cancelled,

    /// <summary>Validation failed, an unexpected execution error occurred, or the output did not match the requested schema.</summary>
    Failed

}
