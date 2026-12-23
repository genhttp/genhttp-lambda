using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Services.Agents;

[Summary("One message to the assistant, and what came of it.")]
public sealed record AssistantRun(
    [Summary("The id of the run")]
    string Id,
    [Summary("`queued`, `running`, `done`, `failed` or `cancelled`")]
    string State,
    [Summary("What was asked")]
    string Prompt,
    [Summary("When it was asked")]
    DateTime Created,
    [Summary("What it did so far, the newest last - of a long run the most recent ones")]
    IReadOnlyList<AgentStep> Steps,
    [Summary("How many steps before those are left out")]
    int Earlier,
    [Summary("What it changed, lambda by lambda, by the platform's records - of all its steps")]
    IReadOnlyList<AssistantChange> Changes,
    [Summary("What it answered, in Markdown - or asked, where `asked` is set")]
    string? Reply = null,
    [Summary("Whether it ended with a question, which the next message answers")]
    bool Asked = false,
    [Summary("Why it did not finish: `timeout`, `turns`, `unauthorised`, `lost`, `cancelled` or `failed`")]
    string? Reason = null,
    [Summary("What went wrong, in the words of whatever it went wrong in")]
    string? Detail = null,
    [Summary("What it waits for, while it is not worked on")]
    RunWait? Wait = null,
    [Summary("How long it worked so far, in seconds")]
    int Seconds = 0,
    [Summary("How long it may work, in seconds; absent for one without a limit")]
    int? TimeLimit = null,
    [Summary("The value of each option it runs on")]
    IReadOnlyDictionary<string, string>? Options = null,
    [Summary("The files the message came with")]
    IReadOnlyList<RunFile>? Attachments = null,
    [Summary("The files it handed back")]
    IReadOnlyList<RunFile>? Files = null
);
