namespace GenHTTP.Lambda.Api.Agents;

/// <summary>
/// A self-contained input file passed into an <see cref="AgentTaskRequest"/>.
/// </summary>
/// <remarks>
/// Unlike <see cref="AgentAttachment"/> for build runs, app task containers have
/// no access to platform APIs or MCP servers, so input bytes travel directly with
/// the request and are never persisted or logged.
/// </remarks>
/// <param name="Name">File name as seen by the model</param>
/// <param name="MediaType">MIME media type (for example <c>text/plain</c> or <c>image/png</c>)</param>
/// <param name="Content">Raw file bytes</param>
public sealed record AgentTaskAttachment(string Name, string MediaType, ReadOnlyMemory<byte> Content)
{

    /// <summary>
    /// Leaves file content out, should a record be printed.
    /// </summary>
    public override string ToString() => $"AgentTaskAttachment {{ Name = {Name}, MediaType = {MediaType}, Bytes = {Content.Length} }}";

}
