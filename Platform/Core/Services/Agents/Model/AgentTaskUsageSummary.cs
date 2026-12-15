using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Services.Agents;

/// <summary>
/// Aggregate usage counts for deployed lambda app tasks over a window of days,
/// never naming individual lambdas or prompts.
/// </summary>
[Summary("Aggregate usage of the built-in agent capability by deployed lambdas over the window, without naming lambdas or prompts.")]
public sealed record AgentTaskUsageSummary(
    [Summary("Total spent app-task queries over the window")]
    int Queries,
    [Summary("App tasks that completed successfully")]
    int Completed,
    [Summary("App tasks that failed, were declined, timed out, or were cancelled after starting")]
    int Failed,
    [Summary("Aggregate execution time across spent app tasks, in seconds")]
    long Seconds,
    [Summary("Distinct lambdas that ran at least one app task over the window")]
    int Lambdas
);
