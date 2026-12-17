using System.Reflection;

using GenHTTP.Lambda.Capabilities.Serialization;

using ProtoBuf.Meta;

namespace GenHTTP.Lambda.Services.Deployment.Serialization;

/// <summary>
/// Hardened <see cref="IProtobufSerializer"/> implementation backed by an
/// isolated <see cref="RuntimeTypeModel"/> per lambda: never touches
/// <see cref="RuntimeTypeModel.Default"/>, never enables <c>DynamicType</c>
/// or <c>SkipConstructor</c>, and validates every target type at runtime.
/// </summary>
internal sealed class LambdaProtobufSerializer : IProtobufSerializer
{
    private readonly SerializationTypeGuard _guard;

    private readonly RuntimeTypeModel _model = RuntimeTypeModel.Create("Lambda");

    private readonly HashSet<Type> _registered = [];

    private readonly Lock _lock = new();

    internal LambdaProtobufSerializer(SerializationTypeGuard guard)
    {
        _guard = guard;
    }

    #region Functionality

    public byte[] Serialize<T>(T value)
    {
        _guard.EnsureSerializable(typeof(T), value);

        EnsureRegistered(typeof(T));

        using var buffer = new MemoryStream();

        _model.Serialize(buffer, value);

        return buffer.ToArray();
    }

    public async ValueTask SerializeAsync<T>(Stream target, T value, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(target);

        var bytes = Serialize(value);

        await target.WriteAsync(bytes, cancellation);
    }

    public T? Deserialize<T>(ReadOnlySpan<byte> data)
    {
        SerializationBounds.EnsurePayloadSize(data.Length, "ProtoBuf");

        _guard.EnsureDeserializable(typeof(T));

        EnsureRegistered(typeof(T));

        using var stream = new MemoryStream(data.ToArray(), writable: false);

        return (T?)_model.Deserialize(stream, null, typeof(T));
    }

    public T? Deserialize<T>(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);

        return Deserialize<T>(data.AsSpan());
    }

    public async ValueTask<T?> DeserializeAsync<T>(Stream data, CancellationToken cancellation = default)
    {
        _guard.EnsureDeserializable(typeof(T));

        var bytes = await SerializationBounds.ReadBoundedAsync(data, "ProtoBuf", cancellation);

        return Deserialize<T>(bytes.AsSpan());
    }

    #endregion

    #region Model Registration

    private void EnsureRegistered(Type root)
    {
        lock (_lock)
        {
            Register(root);
        }
    }

    private void Register(Type type)
    {
        if (!_registered.Add(type))
        {
            return;
        }

        if (type.IsArray)
        {
            Register(type.GetElementType()!);
            return;
        }

        if (type.IsGenericType)
        {
            foreach (var arg in type.GetGenericArguments())
            {
                Register(arg);
            }
        }

        if (!_guard.IsLambdaType(type) || type.IsEnum || type.IsInterface || type.IsAbstract)
        {
            return;
        }

        if (_model.IsDefined(type))
        {
            return;
        }

        var meta = _model.Add(type, applyDefaultBehaviour: false);
        meta.UseConstructor = true;

        var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                             .Where(p => p.GetIndexParameters().Length == 0
                                      && p.CanRead && p.GetMethod?.IsPublic == true
                                      && p.CanWrite && p.SetMethod?.IsPublic == true
                                      && !p.IsDefined(typeof(SerializedIgnoreAttribute), inherit: true))
                             .ToList();

        var explicitTags = new HashSet<int>();
        var unnumbered = new List<PropertyInfo>();
        var maxExplicit = 0;

        foreach (var property in properties)
        {
            if (property.GetCustomAttribute<SerializedOrderAttribute>() is { } order)
            {
                if (!explicitTags.Add(order.Order))
                {
                    throw new InvalidOperationException($"Type '{type.Name}' has duplicate [SerializedOrder({order.Order})] attributes.");
                }

                meta.Add(order.Order, property.Name);

                if (order.Order > maxExplicit)
                {
                    maxExplicit = order.Order;
                }
            }
            else
            {
                unnumbered.Add(property);
            }
        }

        var nextTag = maxExplicit + 1;

        foreach (var property in unnumbered.OrderBy(p => p.Name, StringComparer.Ordinal))
        {
            meta.Add(nextTag++, property.Name);
        }

        foreach (var property in properties)
        {
            Register(property.PropertyType);
        }
    }

    #endregion

}
