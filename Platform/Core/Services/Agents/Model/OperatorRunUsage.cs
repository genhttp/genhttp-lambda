using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Services.Agents;

[Summary("How the operator used the assistant of the panel over some days, counted apart from what people asked the agent.")]
public sealed record OperatorRunUsage(
    [Summary("How many runs there were")]
    int Runs,
    [Summary("How long they worked, together, in seconds")]
    long Seconds,
    [Summary("The runs and their time by each value of each option they ran on")]
    IReadOnlyList<OptionUsage> Options,
    [Summary("The tokens they read, where the agent says")]
    long? InputTokens = null,
    [Summary("The tokens they wrote, where the agent says")]
    long? OutputTokens = null
);
