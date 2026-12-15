using System;
using System.Collections.Generic;

namespace GenHTTP.Lambda.Capabilities.Agent;

/// <summary>
/// Parameters for an <see cref="ILambdaAgent.RunAsync"/> invocation.
/// </summary>
/// <param name="Prompt">Task or end-user input (treated as untrusted data)</param>
/// <param name="SystemPrompt">Optional application instructions, kept strictly separate from <paramref name="Prompt"/></param>
/// <param name="Attachments">Optional input files provided to the agent</param>
/// <param name="OutputSchema">Optional JSON Schema string describing the expected structured JSON object</param>
/// <param name="Timeout">Optional maximum duration for this task, capped by the operator's configured maximum</param>
public sealed record AgentRequest(string Prompt, string? SystemPrompt = null, IReadOnlyList<AgentInputFile>? Attachments = null,
                                  string? OutputSchema = null, TimeSpan? Timeout = null);
