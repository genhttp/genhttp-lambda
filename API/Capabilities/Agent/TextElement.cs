namespace GenHTTP.Lambda.Capabilities.Agent;

/// <summary>
/// A text or Markdown output block returned by the agent.
/// </summary>
/// <param name="Text">Text content produced by the agent</param>
public sealed record TextElement(string Text) : AgentElement;
