using GenHTTP.Lambda.Services.Meta.Model;

namespace GenHTTP.Lambda.Services.Agents;

/// <summary>
/// Who a call carrying a run's credential turned out to be.
/// </summary>
/// <param name="Author">The run it belongs to, or nothing where the credential is none this installation takes (any more)</param>
/// <param name="Revoked">
/// Whether it was the credential of a run of the operator's that is over. Such
/// a call is refused at every door rather than treated as nobody's: the run
/// read editor keys, and what it still sends with one after it was stopped
/// would otherwise count as the owner's.
/// </param>
public readonly record struct AgentCaller(VersionAuthor? Author, bool Revoked = false)
{

    /// <summary>Nobody known.</summary>
    public static readonly AgentCaller Unknown = new(null);

}
