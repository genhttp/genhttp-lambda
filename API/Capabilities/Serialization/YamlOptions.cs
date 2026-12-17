namespace GenHTTP.Lambda.Capabilities.Serialization;

/// <summary>
/// Safe options controlling YAML serialization, deserialization and parsing
/// through <see cref="IYamlSerializer"/>.
/// </summary>
/// <remarks>
/// Non-public constructors, non-public properties and custom tag resolvers
/// remain disabled. <paramref name="MaxDepth"/> is clamped by the platform
/// to a safe bound.
/// </remarks>
/// <param name="Naming">Property naming convention (default <see cref="YamlNaming.CamelCase"/>)</param>
/// <param name="IgnoreUnmatchedProperties">Ignore YAML keys that do not match a property on the target type</param>
/// <param name="OmitNulls">Omit properties with <c>null</c> values when writing</param>
/// <param name="MaxDepth">Maximum nesting depth when reading or writing (clamped by the platform to 1..64)</param>
public sealed record YamlOptions(
    YamlNaming Naming = YamlNaming.CamelCase,
    bool IgnoreUnmatchedProperties = true,
    bool OmitNulls = false,
    int MaxDepth = 64
)
{

    /// <summary>Default YAML options (camelCase, ignore unmatched properties).</summary>
    public static YamlOptions Default { get; } = new();

}
