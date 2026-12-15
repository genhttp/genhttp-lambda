namespace GenHTTP.Lambda.Api.Agents;

/// <summary>
/// Task-specific capabilities and limits of an <see cref="IAgentTaskProvider"/>.
/// </summary>
/// <remarks>
/// Provider-level options and privacy disclosure continue to live on
/// <see cref="AgentCapabilities"/> so they are declared once.
/// </remarks>
/// <param name="Attachments">Which input files a task may carry and how large, or nothing where tasks take text only</param>
/// <param name="ReturnsFiles">Whether tasks may return output files alongside text or structured data</param>
/// <param name="StructuredOutput">Whether tasks enforce a caller-supplied JSON Schema and return structured JSON objects</param>
/// <param name="Limits">Which limits the task runner enforces and what defaults apply when unspecified</param>
/// <param name="DefaultOptions">The integration's own default option values for tasks when the operator leaves them unspecified</param>
public sealed record AgentTaskCapabilities(AgentAttachmentPolicy? Attachments, bool ReturnsFiles, bool StructuredOutput,
                                           AgentLimitSupport Limits, IReadOnlyDictionary<string, string>? DefaultOptions = null);
