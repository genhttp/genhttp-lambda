using System.Collections.Generic;
using System.Linq;

namespace GenHTTP.Lambda.Capabilities.Agent;

/// <summary>
/// Result of a typed <see cref="ILambdaAgent.AskAsync{T}"/> or <see cref="ILambdaAgent.RunAsync{T}"/> call.
/// </summary>
/// <typeparam name="T">Structured output type</typeparam>
/// <param name="Status">Outcome of the task</param>
/// <param name="Value">Deserialized structured output when <see cref="Succeeded"/> is <c>true</c>, otherwise <c>default</c></param>
/// <param name="Elements">Ordered output elements (text, structured objects, files)</param>
/// <param name="Error">Optional concise, sanitized explanation when <see cref="Succeeded"/> is <c>false</c></param>
public sealed record AgentResult<T>(AgentResultStatus Status, T? Value, IReadOnlyList<AgentElement> Elements, string? Error = null)
{

    /// <summary>Whether the task completed successfully and produced a valid <typeparamref name="T"/>.</summary>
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

}
