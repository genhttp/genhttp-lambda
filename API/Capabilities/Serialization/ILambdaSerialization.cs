namespace GenHTTP.Lambda.Capabilities.Serialization;

/// <summary>
/// Hardened, platform-owned serialization for JSON, XML, YAML and ProtoBuf,
/// available to every lambda as <c>Serializer</c> without opt-in.
/// </summary>
/// <remarks>
/// Direct access to general-purpose serialization libraries
/// (<c>System.Text.Json</c>, <c>Newtonsoft.Json</c>, <c>System.Xml</c>,
/// <c>YamlDotNet</c>, <c>ProtoBuf</c>, <c>System.Runtime.Serialization</c>)
/// is disabled inside lambdas so the platform owns serializer configuration:
/// no polymorphic type activation, no external XML entity or URI resolvers,
/// no non-public constructors or fields, bounded nesting depth and payload
/// sizes, and runtime type validation.
/// </remarks>
public interface ILambdaSerialization
{

    /// <summary>JSON serialization, deserialization and safe tree parsing.</summary>
    IJsonSerializer Json { get; }

    /// <summary>XML serialization, deserialization and safe element-tree parsing and formatting.</summary>
    IXmlSerializer Xml { get; }

    /// <summary>YAML serialization, deserialization and safe tree parsing.</summary>
    IYamlSerializer Yaml { get; }

    /// <summary>Binary Protocol Buffers serialization and deserialization.</summary>
    IProtobufSerializer Protobuf { get; }

}
