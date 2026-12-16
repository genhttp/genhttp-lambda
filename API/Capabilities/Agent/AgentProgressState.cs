namespace GenHTTP.Lambda.Capabilities.Agent;

/// <summary>
/// Lifecycle phase of an in-flight agent task.
/// </summary>
public enum AgentProgressState
{

    /// <summary>The task is waiting in the runner queue for an execution slot.</summary>
    Queued,

    /// <summary>The task is actively running.</summary>
    Running,

    /// <summary>The task is temporarily waiting on the model provider (for example rate limits or overload).</summary>
    Waiting

}
