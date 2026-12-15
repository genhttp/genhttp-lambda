using System;

namespace GenHTTP.Lambda.Capabilities.Agent;

/// <summary>
/// An output file returned by the agent.
/// </summary>
/// <param name="Name">Suggested file name</param>
/// <param name="MediaType">MIME media type</param>
/// <param name="Content">Raw file bytes</param>
/// <param name="Description">Optional short description of the file</param>
public sealed record FileElement(string Name, string MediaType, ReadOnlyMemory<byte> Content, string? Description = null) : AgentElement;
