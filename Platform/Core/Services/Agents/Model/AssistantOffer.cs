using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Services.Agents;

[Summary("What the assistant of the panel takes and does.")]
public sealed record AssistantOffer(
    [Summary("The longest message it takes, in characters")]
    int LongestMessage,
    [Summary("The files a message may come with; absent where the agent takes none")]
    AttachmentPolicy? Attachments,
    [Summary("Whether it may hand files back")]
    bool ReturnsFiles,
    [Summary("Whether a run may end with a question, which the next message answers")]
    bool Asks
);
