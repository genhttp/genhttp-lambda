using GenHTTP.Lambda.Api.Agents;
using GenHTTP.Lambda.Data.Entities;

namespace GenHTTP.Lambda.Services.Agents;

/// <summary>
/// A run to hand to the agent system, with what it comes with.
/// </summary>
/// <param name="Run">The run, as it is recorded</param>
/// <param name="Credential">The credential its calls carry, of which the run keeps the hash</param>
/// <param name="Attachments">The ids of the files its message came with</param>
/// <param name="Target">The app it works on, where it works on one</param>
/// <param name="History">What was said before, as the page keeps it - taken where the platform keeps no earlier run</param>
/// <param name="Previous">The run it carries on from, where it does</param>
/// <param name="Busy">What to say where another run is under way already</param>
public sealed record AgentOrder(AgentRunEntity Run, string Credential, IReadOnlyList<string>? Attachments, AgentLambda? Target = null,
                                IReadOnlyList<ConversationTurn>? History = null, AgentRunEntity? Previous = null,
                                string Busy = "A change of this lambda is already under way. Wait for it, or stop it first.")
{

    /// <summary>
    /// Leaves the credential out, should a record be printed.
    /// </summary>
    public override string ToString() => $"AgentOrder {{ Run = {Run.Id} }}";

}
