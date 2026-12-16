namespace GenHTTP.Lambda.Services.UsageReports;

/// <summary>
/// Aggregate usage counts for deployed lambda app tasks over the reporting window,
/// never naming lambdas or prompts.
/// </summary>
/// <param name="Queries">Total spent app-task queries over the window</param>
/// <param name="Completed">App tasks that completed successfully</param>
/// <param name="Failed">App tasks that failed, were declined, timed out, or were cancelled after starting</param>
/// <param name="Seconds">Aggregate execution time in seconds across spent app tasks</param>
/// <param name="Lambdas">Distinct non-demo lambdas that executed at least one app task over the window</param>
public sealed record UsageAgentTasks(int Queries, int Completed, int Failed, long Seconds, int Lambdas);
