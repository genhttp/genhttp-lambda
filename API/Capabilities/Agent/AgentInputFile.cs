using System;

namespace GenHTTP.Lambda.Capabilities.Agent;

/// <summary>
/// An input file attached to an <see cref="AgentRequest"/>.
/// </summary>
/// <param name="Name">File name shown to the agent (for example <c>invoice.pdf</c> or <c>photo.png</c>)</param>
/// <param name="MediaType">MIME media type (for example <c>text/plain</c>, <c>application/json</c>, or <c>image/png</c>)</param>
/// <param name="Content">Raw file bytes</param>
public sealed record AgentInputFile(string Name, string MediaType, ReadOnlyMemory<byte> Content);
