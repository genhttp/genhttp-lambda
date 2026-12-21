using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Services.Agents;

[Summary("One value of an option of the agent's, for labels and display.")]
public sealed record OfferedValue(
    [Summary("What it is called, as the agent integration names it - `opus`, `high`")]
    string Name,
    [Summary("What to call it, with a version where it has one - `Opus 5.6`")]
    string Label
);
