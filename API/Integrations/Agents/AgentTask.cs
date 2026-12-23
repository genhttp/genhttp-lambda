namespace GenHTTP.Lambda.Api.Agents;

/// <summary>
/// What a run is for.
/// </summary>
public enum AgentTask
{

    /// <summary>
    /// Somebody describes an app that does not exist yet: the agent creates a
    /// lambda for it, writes it and puts it online. Whoever asked gets its
    /// editor key from the platform, which knows the lambda the run created.
    /// </summary>
    Build = 0,

    /// <summary>
    /// The owner of an app writes to the agent about it: a question to answer
    /// from what the platform says about it, a setting to change, or a change
    /// of the app - made in a draft, which is tried before it goes online.
    /// </summary>
    Change = 1,

    /// <summary>
    /// Whoever operates the installation asks the agent to do something on it:
    /// to look into a problem, sum up the usage, change a setting, or fix and
    /// change the lambdas on it. It works on no lambda in particular, so it is
    /// handed none, and reaches the operator's tools beside those of a lambda
    /// (<see cref="AgentAccess.Operator"/>). Asked of an agent only that says it
    /// can (<see cref="AgentCapabilities.Operates"/>).
    /// </summary>
    Operate = 2

}
