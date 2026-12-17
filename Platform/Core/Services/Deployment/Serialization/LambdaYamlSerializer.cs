using System.Collections.Concurrent;
using System.Globalization;

using GenHTTP.Lambda.Capabilities.Serialization;

using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;
using YamlDotNet.Serialization.TypeInspectors;

namespace GenHTTP.Lambda.Services.Deployment.Serialization;

/// <summary>
/// Hardened <see cref="IYamlSerializer"/> implementation backed by
/// <c>YamlDotNet</c> with public constructors and public properties only,
/// bounded recursion depth, bounded alias expansion and runtime type validation.
/// </summary>
internal sealed class LambdaYamlSerializer : IYamlSerializer
{
    private readonly SerializationTypeGuard _guard;

    private readonly ConcurrentDictionary<YamlOptions, ISerializer> _serializers = [];

    private readonly ConcurrentDictionary<YamlOptions, IDeserializer> _deserializers = [];

    internal LambdaYamlSerializer(SerializationTypeGuard guard)
    {
        _guard = guard;
    }

    #region Functionality

    public string Serialize<T>(T value, YamlOptions? options = null)
    {
        _guard.EnsureSerializable(typeof(T), value);

        return SerializerFor(options).Serialize(value);
    }

    public byte[] SerializeBytes<T>(T value, YamlOptions? options = null)
        => SerializationBounds.Utf8NoBom.GetBytes(Serialize(value, options));

    public ValueTask SerializeAsync<T>(Stream target, T value, YamlOptions? options = null, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(target);

        var bytes = SerializeBytes(value, options);

        return target.WriteAsync(bytes, cancellation);
    }

    public T? Deserialize<T>(string yaml, YamlOptions? options = null)
    {
        SerializationBounds.EnsureTextSize(yaml, "YAML");

        _guard.EnsureDeserializable(typeof(T));

        var effective = Normalize(options);

        // Parse with bounded parser first to reject deep nesting or alias bombs before object construction
        using var textReader = new StringReader(yaml);

        var parser = new Parser(textReader);

        return DeserializerFor(effective).Deserialize<T>(parser);
    }

    public T? Deserialize<T>(ReadOnlySpan<byte> yaml, YamlOptions? options = null)
    {
        SerializationBounds.EnsurePayloadSize(yaml.Length, "YAML");

        return Deserialize<T>(SerializationBounds.Utf8NoBom.GetString(yaml), options);
    }

    public async ValueTask<T?> DeserializeAsync<T>(Stream yaml, YamlOptions? options = null, CancellationToken cancellation = default)
    {
        _guard.EnsureDeserializable(typeof(T));

        var bytes = await SerializationBounds.ReadBoundedAsync(yaml, "YAML", cancellation);

        return Deserialize<T>(bytes.AsSpan(), options);
    }

    public JsonData Parse(string yaml, YamlOptions? options = null)
    {
        SerializationBounds.EnsureTextSize(yaml, "YAML");

        var maxDepth = Normalize(options).MaxDepth;

        var stream = new YamlStream();

        using (var reader = new StringReader(yaml))
        {
            stream.Load(reader);
        }

        if (stream.Documents.Count == 0 || stream.Documents[0].RootNode is not { } root)
        {
            return JsonData.Null;
        }

        var nodes = 0;

        return ConvertNode(root, 0, maxDepth, ref nodes);
    }

    public JsonData Parse(ReadOnlySpan<byte> yaml, YamlOptions? options = null)
    {
        SerializationBounds.EnsurePayloadSize(yaml.Length, "YAML");

        return Parse(SerializationBounds.Utf8NoBom.GetString(yaml), options);
    }

    public async ValueTask<JsonData> ParseAsync(Stream yaml, YamlOptions? options = null, CancellationToken cancellation = default)
    {
        var bytes = await SerializationBounds.ReadBoundedAsync(yaml, "YAML", cancellation);

        return Parse(bytes.AsSpan(), options);
    }

    #endregion

    #region Builders & Tree Conversion

    private static YamlOptions Normalize(YamlOptions? options)
    {
        var source = options ?? YamlOptions.Default;

        return source with { MaxDepth = SerializationBounds.ClampDepth(source.MaxDepth) };
    }

    private ISerializer SerializerFor(YamlOptions? options)
        => _serializers.GetOrAdd(Normalize(options), BuildSerializer);

    private IDeserializer DeserializerFor(YamlOptions normalized)
        => _deserializers.GetOrAdd(normalized, BuildDeserializer);

    private static ISerializer BuildSerializer(YamlOptions options)
    {
        var builder = new SerializerBuilder()
            .WithNamingConvention(NamingOf(options.Naming))
            .WithMaximumRecursion(options.MaxDepth)
            .WithTypeInspector(inner => new AttributeTypeInspector(inner));

        if (options.OmitNulls)
        {
            builder = builder.ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull);
        }

        return builder.Build();
    }

    private static IDeserializer BuildDeserializer(YamlOptions options)
    {
        var builder = new DeserializerBuilder()
            .WithNamingConvention(NamingOf(options.Naming))
            .WithMaximumRecursion(options.MaxDepth)
            .WithTypeInspector(inner => new AttributeTypeInspector(inner));

        if (options.IgnoreUnmatchedProperties)
        {
            builder = builder.IgnoreUnmatchedProperties();
        }

        return builder.Build();
    }

    private static INamingConvention NamingOf(YamlNaming naming) => naming switch
    {
        YamlNaming.PascalCase => PascalCaseNamingConvention.Instance,
        YamlNaming.Underscored => UnderscoredNamingConvention.Instance,
        YamlNaming.Hyphenated => HyphenatedNamingConvention.Instance,
        _ => CamelCaseNamingConvention.Instance
    };

    private static JsonData ConvertNode(YamlNode node, int depth, int maxDepth, ref int count)
    {
        if (depth > maxDepth)
        {
            throw new InvalidOperationException($"The YAML document exceeds the maximum allowed depth of {maxDepth}.");
        }

        if (++count > SerializationBounds.MaxNodes)
        {
            throw new InvalidOperationException($"The YAML document exceeds the maximum allowed node count of {SerializationBounds.MaxNodes}.");
        }

        switch (node)
        {
            case YamlScalarNode scalar:
                return ConvertScalar(scalar);

            case YamlSequenceNode sequence:
                var items = new List<JsonData>(sequence.Children.Count);

                foreach (var child in sequence.Children)
                {
                    items.Add(ConvertNode(child, depth + 1, maxDepth, ref count));
                }

                return JsonData.FromArray(items);

            case YamlMappingNode mapping:
                var properties = new Dictionary<string, JsonData>(StringComparer.Ordinal);

                foreach (var (keyNode, valueNode) in mapping.Children)
                {
                    var key = keyNode is YamlScalarNode keyScalar ? keyScalar.Value ?? string.Empty : keyNode.ToString();

                    properties[key] = ConvertNode(valueNode, depth + 1, maxDepth, ref count);
                }

                return JsonData.FromObject(properties);

            default:
                return JsonData.Null;
        }
    }

    private static JsonData ConvertScalar(YamlScalarNode scalar)
    {
        var value = scalar.Value;

        if (value == null)
        {
            return JsonData.Null;
        }

        // Quoted scalars are always strings
        if (scalar.Style is ScalarStyle.SingleQuoted or ScalarStyle.DoubleQuoted or ScalarStyle.Literal or ScalarStyle.Folded)
        {
            return JsonData.FromString(value);
        }

        if (value.Length == 0 || value is "null" or "Null" or "NULL" or "~")
        {
            return JsonData.Null;
        }

        if (value is "true" or "True" or "TRUE")
        {
            return JsonData.FromBoolean(true);
        }

        if (value is "false" or "False" or "FALSE")
        {
            return JsonData.FromBoolean(false);
        }

        if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer))
        {
            return JsonData.FromNumber(integer);
        }

        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number))
        {
            return JsonData.FromNumber(number);
        }

        return JsonData.FromString(value);
    }

    #endregion

}

/// <summary>
/// Applies <see cref="SerializedNameAttribute"/> and <see cref="SerializedIgnoreAttribute"/>
/// to YamlDotNet's property descriptors.
/// </summary>
file sealed class AttributeTypeInspector(ITypeInspector inner) : TypeInspectorSkeleton
{

    public override string GetEnumName(Type enumType, string name) => inner.GetEnumName(enumType, name);

    public override string GetEnumValue(object enumValue) => inner.GetEnumValue(enumValue);

    public override bool HasParseMethod(Type type) => inner.HasParseMethod(type);

    public override object? Parse(string value, Type expectedType) => inner.Parse(value, expectedType);

    public override IEnumerable<IPropertyDescriptor> GetProperties(Type type, object? container)
    {
        foreach (var descriptor in inner.GetProperties(type, container))
        {
            if (descriptor.GetCustomAttribute<SerializedIgnoreAttribute>() != null)
            {
                continue;
            }

            if (descriptor.GetCustomAttribute<SerializedNameAttribute>() is { } named)
            {
                yield return new RenamedPropertyDescriptor(descriptor, named.Name);
            }
            else
            {
                yield return descriptor;
            }
        }
    }

}

file sealed class RenamedPropertyDescriptor(IPropertyDescriptor inner, string name) : IPropertyDescriptor
{

    public string Name => name;

    public bool AllowNulls => inner.AllowNulls;

    public bool CanWrite => inner.CanWrite;

    public Type Type => inner.Type;

    public Type? TypeOverride { get => inner.TypeOverride; set => inner.TypeOverride = value; }

    public int Order { get => inner.Order; set => inner.Order = value; }

    public ScalarStyle ScalarStyle { get => inner.ScalarStyle; set => inner.ScalarStyle = value; }

    public bool Required => inner.Required;

    public Type? ConverterType => inner.ConverterType;

    public T? GetCustomAttribute<T>() where T : Attribute => inner.GetCustomAttribute<T>();

    public IObjectDescriptor Read(object target) => inner.Read(target);

    public void Write(object target, object? value) => inner.Write(target, value);

}
