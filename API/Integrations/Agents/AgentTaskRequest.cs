namespace GenHTTP.Lambda.Api.Agents;

/// <summary>
/// A single AI task submitted by a deployed lambda through the <c>agent</c> capability.
/// </summary>
/// <remarks>
/// Strict trust hierarchy: the integration owns the outermost harness and safety
/// system prompt; <see cref="SystemPrompt"/> carries application instructions;
/// <see cref="Prompt"/> and <see cref="Attachments"/> carry untrusted input data.
///
/// End-user content is never included in <see cref="ToString"/> so logs and
/// diagnostics cannot leak it by accident.
/// </remarks>
/// <param name="Id">Unique identifier of this task invocation</param>
/// <param name="Prompt">Untrusted task or end-user input</param>
/// <param name="SystemPrompt">Optional application instructions, kept strictly separate from <paramref name="Prompt"/></param>
/// <param name="Attachments">Self-contained input files supplied with the task</param>
/// <param name="OutputSchema">Optional JSON Schema string the structured output object must satisfy</param>
/// <param name="Options">Operator-resolved provider options; empty means the integration's task default</param>
/// <param name="Limits">Effective timeout and turn limits for this task</param>
/// <param name="Scope">Opaque tenant/lambda scope identifier for fairness and concurrency enforcement</param>
public sealed record AgentTaskRequest(string Id, string Prompt, string? SystemPrompt, IReadOnlyList<AgentTaskAttachment> Attachments,
                                      string? OutputSchema, IReadOnlyDictionary<string, string> Options, AgentLimits Limits, string Scope)
{

    /// <summary>
    /// Leaves prompt, system prompt, schema, and attachment content out, should a record be printed.
    /// </summary>
    public override string ToString() => $"AgentTaskRequest {{ Id = {Id}, Scope = {Scope}, Attachments = {Attachments.Count}, HasSchema = {OutputSchema != null} }}";

}
