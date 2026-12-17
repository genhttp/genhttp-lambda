namespace GenHTTP.Lambda.Capabilities.Serialization;

/// <summary>
/// Safe options controlling JSON serialization, deserialization and parsing
/// through <see cref="IJsonSerializer"/>.
/// </summary>
/// <remarks>
/// Exposes only value-type formatting and matching options; polymorphic type
/// resolvers and custom converters remain under platform control.
/// <paramref name="MaxDepth"/> is clamped by the platform to a safe bound.
/// </remarks>
/// <param name="CamelCase">Use camelCase property names (default <c>true</c>, matching GenHTTP web routes)</param>
/// <param name="Indented">Format output with indentation and line breaks</param>
/// <param name="IgnoreNulls">Omit properties with <c>null</c> values when writing</param>
/// <param name="EnumsAsStrings">Read and write enum values as their names instead of integers</param>
/// <param name="CaseInsensitive">Match property names case-insensitively when reading (default <c>true</c>)</param>
/// <param name="AllowTrailingCommas">Permit trailing commas in objects and arrays when reading</param>
/// <param name="AllowComments">Skip JavaScript-style comments when reading</param>
/// <param name="MaxDepth">Maximum nesting depth when reading or writing (clamped by the platform to 1..64)</param>
public sealed record JsonOptions(
    bool CamelCase = true,
    bool Indented = false,
    bool IgnoreNulls = false,
    bool EnumsAsStrings = false,
    bool CaseInsensitive = true,
    bool AllowTrailingCommas = false,
    bool AllowComments = false,
    int MaxDepth = 64
)
{

    /// <summary>Default web-oriented JSON options (camelCase, case-insensitive, compact).</summary>
    public static JsonOptions Default { get; } = new();

    /// <summary>Indented JSON options for human-readable output.</summary>
    public static JsonOptions Pretty { get; } = new(Indented: true);

}
