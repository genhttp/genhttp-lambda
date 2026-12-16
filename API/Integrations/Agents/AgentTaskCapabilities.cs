namespace GenHTTP.Lambda.Api.Agents;

/// <summary>
/// Task-specific capabilities and limits of an <see cref="IAgentTaskProvider"/>.
/// </summary>
/// <remarks>
/// Provider-level options live on <see cref="AgentCapabilities"/> so they are
/// declared once. The disclosure does not: a build run sends the app's code,
/// records and logs and may reach the web, a task only what the app's code
/// hands it - owners deciding whether their app may ask are told the latter.
/// </remarks>
/// <param name="Attachments">Which input files a task may carry and how large, or nothing where tasks take text only</param>
/// <param name="ReturnsFiles">Whether tasks may return output files alongside text or structured data</param>
/// <param name="StructuredOutput">Whether tasks enforce a caller-supplied JSON Schema and return structured JSON objects</param>
/// <param name="Limits">Which limits the task runner enforces and what defaults apply when unspecified</param>
/// <param name="DefaultOptions">The integration's own default option values for tasks when the operator leaves them unspecified</param>
/// <param name="Disclosure">Where what a task carries goes: who runs the model, and what of the task reaches them</param>
public sealed record AgentTaskCapabilities(AgentAttachmentPolicy? Attachments, bool ReturnsFiles, bool StructuredOutput,
                                           AgentLimitSupport Limits, IReadOnlyDictionary<string, string>? DefaultOptions = null,
                                           AgentDisclosure? Disclosure = null);
