namespace GenHTTP.Lambda.Api.Agents;

/// <summary>
/// A structured JSON object output block produced by a task.
/// </summary>
/// <param name="Json">Serialized JSON value</param>
/// <param name="Name">Optional logical name for the object</param>
public sealed record AgentTaskObject(string Json, string? Name = null) : AgentTaskElement
{

    /// <summary>
    /// Leaves JSON payload out, should a record be printed.
    /// </summary>
    public override string ToString() => $"AgentTaskObject {{ Name = {Name}, Length = {Json.Length} }}";

}
