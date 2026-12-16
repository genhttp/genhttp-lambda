using GenHTTP.Lambda.Api.Agents;

namespace GenHTTP.Lambda.Services.Agents;

/// <summary>
/// What a run runs on, as configured by the operator over the integration's defaults.
/// </summary>
/// <param name="Options">The value of every option of the integration's, by option name</param>
/// <param name="Limits">What the run may take</param>
public sealed record AgentChoice(IReadOnlyDictionary<string, string> Options, AgentLimits Limits);
