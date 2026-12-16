namespace GenHTTP.Lambda.Api.Agents;

/// <summary>
/// A plain text or Markdown output block produced by a task.
/// </summary>
/// <param name="Text">Text content returned by the model</param>
public sealed record AgentTaskText(string Text) : AgentTaskElement
{

    /// <summary>
    /// Leaves text content out, should a record be printed.
    /// </summary>
    public override string ToString() => $"AgentTaskText {{ Length = {Text.Length} }}";

}
