using System;

namespace GenHTTP.Lambda.Capabilities.Serialization;

/// <summary>
/// Excludes a property from JSON, XML, YAML and ProtoBuf serialization and
/// deserialization through <see cref="ILambdaSerialization"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class SerializedIgnoreAttribute : Attribute
{

}
