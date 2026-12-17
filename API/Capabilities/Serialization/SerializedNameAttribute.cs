using System;

namespace GenHTTP.Lambda.Capabilities.Serialization;

/// <summary>
/// Overrides the serialized name of a property, type or enum value across
/// JSON, XML and YAML when using <see cref="ILambdaSerialization"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Enum | AttributeTargets.Field)]
public sealed class SerializedNameAttribute : Attribute
{

    /// <summary>The serialized name to use.</summary>
    public string Name { get; }

    /// <summary>Overrides the serialized name of the annotated member or type.</summary>
    public SerializedNameAttribute(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("A serialized name must not be empty.", nameof(name));
        }

        Name = name;
    }

}
