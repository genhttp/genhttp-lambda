namespace GenHTTP.Lambda.Api.Agents;

/// <summary>
/// How the agent reaches the platform, and as which run.
/// </summary>
/// <remarks>
/// The agent uses the platform's doors as any client does. Every call it
/// makes - to MCP, to the REST API, as git - carries the credential in the
/// header named here: by it the platform knows which run the call belongs
/// to, records what it did and marks what it saved as this run's, on the
/// options it ran on. The credential grants nothing of its own; the editor
/// key does that. It is a secret all the same: never logged, never shown.
///
/// The addresses are the platform's public ones, or its paths where it has
/// none. An agent system configured with where each installation it serves
/// is may connect there instead, so that what an installation sends cannot
/// point it anywhere else.
///
/// The credential of a run for the operator (<see cref="AgentTask.Operate"/>)
/// opens the operator's endpoint as well, for exactly as long as the run is
/// under way: once the run ended or was stopped, every door refuses it. The
/// installation's admin token is never handed to an agent.
/// </remarks>
/// <param name="Mcp">Where the platform's MCP endpoint answers</param>
/// <param name="Api">Where its REST API answers, below which <see cref="AgentAttachment.Path"/> and the OpenAPI description are</param>
/// <param name="CredentialHeader">The header every call carries the credential in</param>
/// <param name="Credential">The run's credential</param>
/// <param name="Operator">Where the operator's MCP endpoint answers, for a run of the operator's; nothing for any other, which has no business there</param>
public sealed record AgentAccess(string Mcp, string Api, string CredentialHeader, string Credential, string? Operator = null)
{

    /// <summary>
    /// Leaves the credential out, should a record be printed.
    /// </summary>
    public override string ToString() => $"AgentAccess {{ Mcp = {Mcp}, Api = {Api}, CredentialHeader = {CredentialHeader}, Operator = {Operator} }}";

}
