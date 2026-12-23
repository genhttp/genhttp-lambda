namespace GenHTTP.Lambda.Services.Agents;

/// <summary>
/// What the panel sends with a message to the assistant, before it is checked.
/// </summary>
/// <remarks>
/// No options and no limits: those are the installation's, set once in the
/// agent's settings.
/// </remarks>
/// <param name="Prompt">What was asked; left out only to try again what stopped before it was done</param>
/// <param name="Attachments">The ids of the files the message comes with, uploaded before</param>
public sealed record AssistantAsk(string? Prompt, IReadOnlyList<string>? Attachments = null);
