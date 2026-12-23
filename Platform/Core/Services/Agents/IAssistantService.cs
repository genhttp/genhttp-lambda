using GenHTTP.Lambda.Api.Agents;

namespace GenHTTP.Lambda.Services.Agents;

/// <summary>
/// The assistant of the administration panel: the installation's agent,
/// working for whoever operates it.
/// </summary>
/// <remarks>
/// <para>
/// There where the agent takes runs of the operator's
/// (<see cref="AgentCapabilities.Operates"/>) and the operator's tools are
/// there for it to use - and for nobody to switch on. Whether the agent builds
/// apps or changes them for owners has no say in it.
/// </para>
/// <para>
/// A conversation is the runs that began with the same one, in the platform's
/// records like every run: found again from any browser, on any server, for as
/// long as runs are kept. Who may read one or write in one is whoever holds
/// the admin token, which is the door's to check.
/// </para>
/// </remarks>
public interface IAssistantService
{

    /// <summary>
    /// Whether this installation has an assistant.
    /// </summary>
    bool Available { get; }

    /// <summary>
    /// Says that the operator's tools are served, without which there is
    /// nothing for an assistant to work with: the operator's MCP endpoint does
    /// as a host puts it in place.
    /// </summary>
    void ToolsServed();

    /// <summary>
    /// What a message may come with, and what the assistant does.
    /// </summary>
    AssistantOffer Offer();

    /// <summary>
    /// The conversations that were written in last, the newest first.
    /// </summary>
    ValueTask<IReadOnlyList<AssistantConversationListing>> ListAsync(int take, CancellationToken cancellation = default);

    /// <summary>
    /// A conversation with everything in it.
    /// </summary>
    ValueTask<AssistantConversation> ReadAsync(string conversation, CancellationToken cancellation = default);

    /// <summary>
    /// Hands the assistant a message: the first of a new conversation, or the
    /// next of one - which answers what the last run asked, where it asked.
    /// </summary>
    /// <param name="conversation">The conversation to go on with, or nothing to begin one</param>
    /// <param name="ask">The message</param>
    /// <returns>The conversation it is in, and its run</returns>
    ValueTask<(string Conversation, AssistantRun Run)> AskAsync(string? conversation, AssistantAsk ask);

    /// <summary>
    /// Stops what the assistant does in a conversation: from this moment on
    /// nothing it still sends is taken, whether or not the agent system
    /// answers. What it did stays done.
    /// </summary>
    ValueTask<AssistantRun> StopAsync(string conversation);

    /// <summary>
    /// The last run of a conversation as it is now, each time it changes, until
    /// it ended - and nothing every so often while nothing changes, which a
    /// listener answers to keep its connection.
    /// </summary>
    IAsyncEnumerable<AssistantRun?> FollowAsync(string conversation, CancellationToken cancellation = default);

    /// <summary>
    /// Keeps a file for a message to come, if the agent takes such files.
    /// </summary>
    ValueTask<RunFile> AttachAsync(string? name, string? type, ReadOnlyMemory<byte> content, CancellationToken cancellation = default);

    /// <summary>
    /// A file that travelled with a run of the operator's, and what it holds -
    /// or nothing.
    /// </summary>
    ValueTask<(RunFile File, byte[] Content)?> ReadFileAsync(string? id, CancellationToken cancellation = default);

}
