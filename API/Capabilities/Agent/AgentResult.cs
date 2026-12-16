using System.Collections.Generic;
using System.Linq;

namespace GenHTTP.Lambda.Capabilities.Agent;

/// <summary>
/// Result of an untyped <see cref="ILambdaAgent.AskAsync"/> or <see cref="ILambdaAgent.RunAsync"/> call.
/// </summary>
/// <param name="Status">Outcome of the task</param>
/// <param name="Elements">Ordered output elements (text, structured objects, files)</param>
/// <param name="Error">Optional concise, sanitized explanation when <see cref="Succeeded"/> is <c>false</c></param>
public sealed record AgentResult(AgentResultStatus Status, IReadOnlyList<AgentElement> Elements, string? Error = null)
{

    /// <summary>Whether the task completed successfully.</summary>
    public bool Succeeded => Status == AgentResultStatus.Completed;

    /// <summary>Combined text output across all <see cref="TextElement"/> items, or <c>null</c> when none were returned.</summary>
    public string? Text
    {
        get
        {
            var texts = Elements.OfType<TextElement>().Select(e => e.Text).ToList();
            return texts.Count > 0 ? string.Join("\n\n", texts) : null;
        }
    }

    /// <summary>All output files returned by the task.</summary>
    public IReadOnlyList<FileElement> Files => [.. Elements.OfType<FileElement>()];

    /// <summary>All structured JSON objects returned by the task.</summary>
    public IReadOnlyList<ObjectElement> Objects => [.. Elements.OfType<ObjectElement>()];

    /// <summary>
    /// Deserializes the first structured <see cref="ObjectElement"/> into <typeparamref name="T"/>,
    /// or returns <c>default</c> when no structured object is present.
    /// </summary>
    public T? Read<T>() => Elements.OfType<ObjectElement>().FirstOrDefault() is { } obj ? obj.Read<T>() : default;

}
