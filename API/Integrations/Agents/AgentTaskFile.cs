namespace GenHTTP.Lambda.Api.Agents;

/// <summary>
/// An output file produced by a task.
/// </summary>
/// <param name="Name">Suggested file name</param>
/// <param name="MediaType">MIME media type</param>
/// <param name="Content">Raw file bytes</param>
/// <param name="Description">Optional short description of the file</param>
public sealed record AgentTaskFile(string Name, string MediaType, ReadOnlyMemory<byte> Content, string? Description = null) : AgentTaskElement
{

    /// <summary>
    /// Leaves file bytes out, should a record be printed.
    /// </summary>
    public override string ToString() => $"AgentTaskFile {{ Name = {Name}, MediaType = {MediaType}, Bytes = {Content.Length} }}";

}
