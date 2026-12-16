using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Services.Agents;

/// <remarks>
/// What a page needs to know about the installation's agent: whether a file
/// may be attached and which, what the agent does, and its option labels and
/// active defaults for display.
/// </remarks>
[Summary("What the installation's agent does, which files a message may come with, and its active option metadata.")]
public sealed record AgentOffer(
    [Summary("The options of the installation's agent - such as model and effort - with their labels and active defaults")]
    IReadOnlyList<OfferedOption> Options,
    [Summary("The files a message may come with; absent where the agent takes none, and no file is to be offered")]
    AttachmentPolicy? Attachments = null,
    [Summary("Whether the agent may hand files back to the person")]
    bool ReturnsFiles = false,
    [Summary("Whose web pages the agent reads: `none`, `named` (the sites the person names) or `any`")]
    string Web = "none",
    [Summary("Whether the agent searches the web")]
    bool Searches = false,
    [Summary("Whether a run can be stopped")]
    bool Cancels = true,
    [Summary("Whether a run may end with a question, which the next message answers")]
    bool Asks = false
);
