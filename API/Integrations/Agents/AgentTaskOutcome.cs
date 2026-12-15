namespace GenHTTP.Lambda.Api.Agents;

/// <summary>
/// How a task executed by <see cref="IAgentTaskProvider"/> ended.
/// </summary>
public enum AgentTaskOutcome
{

    /// <summary>The task finished normally.</summary>
    Completed = 0,

    /// <summary>The model declined the task for safety or policy reasons.</summary>
    Declined = 1,

    /// <summary>The task exceeded its configured execution time limit.</summary>
    TimedOut = 2,

    /// <summary>The task exceeded its configured maximum number of turns.</summary>
    OutOfSteps = 3,

    /// <summary>The agent runner queue was full or rejected the task due to load.</summary>
    Busy = 4,

    /// <summary>The agent runner was unreachable or misconfigured.</summary>
    Unavailable = 5,

    /// <summary>The model provider rejected the runner's credentials.</summary>
    SignInFailed = 6,

    /// <summary>The task was cancelled before completing.</summary>
    Cancelled = 7,

    /// <summary>The task ended with an unexpected execution or validation error.</summary>
    Failed = 8

}
