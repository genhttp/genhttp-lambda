namespace GenHTTP.Lambda.Capabilities.Serialization;

/// <summary>
/// Naming convention used when serializing and deserializing YAML properties
/// through <see cref="IYamlSerializer"/>.
/// </summary>
public enum YamlNaming
{
    /// <summary><c>camelCase</c> property names (default).</summary>
    CamelCase = 0,

    /// <summary><c>PascalCase</c> property names.</summary>
    PascalCase = 1,

    /// <summary><c>snake_case</c> property names.</summary>
    Underscored = 2,

    /// <summary><c>kebab-case</c> property names.</summary>
    Hyphenated = 3
}
