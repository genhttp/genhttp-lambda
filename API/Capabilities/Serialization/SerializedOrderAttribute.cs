using System;

namespace GenHTTP.Lambda.Capabilities.Serialization;

/// <summary>
/// Assigns a stable, positive field number to a property for binary Protocol
/// Buffers serialization through <see cref="IProtobufSerializer"/>.
/// </summary>
/// <remarks>
/// Adding this attribute preserves wire compatibility when properties are added
/// or reordered across versions. Numbers must be positive and unique within a type.
/// </remarks>
[AttributeUsage(AttributeTargets.Property)]
public sealed class SerializedOrderAttribute : Attribute
{

    /// <summary>The positive ProtoBuf field number.</summary>
    public int Order { get; }

    /// <summary>Assigns a positive field number to the annotated property.</summary>
    public SerializedOrderAttribute(int order)
    {
        if (order <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(order), "A serialized field order must be greater than zero.");
        }

        Order = order;
    }

}
