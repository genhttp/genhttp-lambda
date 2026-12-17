namespace GenHTTP.Lambda.Capabilities.Serialization;

/// <summary>
/// Safe options controlling XML serialization, deserialization, parsing and
/// formatting through <see cref="IXmlSerializer"/>.
/// </summary>
/// <remarks>
/// DTD processing and external entity resolution are always prohibited and
/// cannot be enabled through these options. <paramref name="MaxDepth"/> is
/// clamped by the platform to a safe bound.
/// </remarks>
/// <param name="Indented">Format output XML with indentation and line breaks</param>
/// <param name="OmitDeclaration">Omit the leading <c>&lt;?xml ...?&gt;</c> declaration when writing</param>
/// <param name="MaxDepth">Maximum element nesting depth when reading or writing (clamped by the platform to 1..64)</param>
public sealed record XmlOptions(
    bool Indented = false,
    bool OmitDeclaration = false,
    int MaxDepth = 64
)
{

    /// <summary>Default compact XML options.</summary>
    public static XmlOptions Default { get; } = new();

    /// <summary>Indented XML options for human-readable output.</summary>
    public static XmlOptions Pretty { get; } = new(Indented: true);

}
