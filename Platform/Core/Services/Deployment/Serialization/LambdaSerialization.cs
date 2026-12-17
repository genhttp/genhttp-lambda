using System.Reflection;

using GenHTTP.Lambda.Capabilities.Serialization;

namespace GenHTTP.Lambda.Services.Deployment.Serialization;

/// <summary>
/// Platform-owned implementation of <see cref="ILambdaSerialization"/>,
/// instantiated per compiled lambda assembly so runtime type validation
/// restricts serialization to safe data types and types declared by that lambda.
/// </summary>
/// <remarks>
/// Holds no reference to the platform or its services, so nothing keeps a
/// disposed platform alive.
/// </remarks>
internal sealed class LambdaSerialization : ILambdaSerialization
{

    public IJsonSerializer Json { get; }

    public IXmlSerializer Xml { get; }

    public IYamlSerializer Yaml { get; }

    public IProtobufSerializer Protobuf { get; }

    internal LambdaSerialization(Assembly lambdaAssembly)
    {
        var guard = new SerializationTypeGuard(lambdaAssembly);

        Json = new LambdaJsonSerializer(guard);
        Xml = new LambdaXmlSerializer(guard);
        Yaml = new LambdaYamlSerializer(guard);
        Protobuf = new LambdaProtobufSerializer(guard);
    }

}
