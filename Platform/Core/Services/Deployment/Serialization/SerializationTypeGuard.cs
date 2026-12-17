using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Reflection;

using GenHTTP.Lambda.Capabilities.Serialization;

namespace GenHTTP.Lambda.Services.Deployment.Serialization;

/// <summary>
/// Runtime defense-in-depth validator ensuring the platform's serialization
/// capability only serializes and deserializes safe data types: primitives,
/// well-known value types, safe collections, and types declared by the lambda
/// itself - never host, BCL, database or framework gadget types.
/// </summary>
/// <remarks>
/// Supplements compile-time <see cref="Compilation.HostGuard"/> checks so that
/// even if a type reaches a serializer indirectly through generics, base types
/// or <c>object</c> values, non-data types are rejected before any underlying
/// serializer inspects or instantiates them.
/// </remarks>
internal sealed class SerializationTypeGuard
{
    private const int MaxVisitedTypes = 512;

    private const int MaxGraphValues = 10_000;

    private static readonly HashSet<Type> SafeScalars =
    [
        typeof(bool), typeof(byte), typeof(sbyte), typeof(short), typeof(ushort),
        typeof(int), typeof(uint), typeof(long), typeof(ulong), typeof(Int128), typeof(UInt128),
        typeof(float), typeof(double), typeof(decimal), typeof(Half),
        typeof(char), typeof(string),
        typeof(DateTime), typeof(DateTimeOffset), typeof(DateOnly), typeof(TimeOnly), typeof(TimeSpan),
        typeof(Guid), typeof(Uri), typeof(Version),
        typeof(JsonData), typeof(XmlData)
    ];

    private static readonly HashSet<Type> SafeSingleCollections =
    [
        typeof(List<>), typeof(IList<>), typeof(IReadOnlyList<>),
        typeof(ICollection<>), typeof(IReadOnlyCollection<>), typeof(IEnumerable<>),
        typeof(HashSet<>), typeof(ISet<>), typeof(IReadOnlySet<>),
        typeof(Queue<>), typeof(Stack<>),
        typeof(Collection<>), typeof(ReadOnlyCollection<>),
        typeof(ImmutableArray<>), typeof(ImmutableList<>), typeof(ImmutableHashSet<>)
    ];

    private static readonly HashSet<Type> SafePairCollections =
    [
        typeof(Dictionary<,>), typeof(IDictionary<,>), typeof(IReadOnlyDictionary<,>),
        typeof(SortedDictionary<,>), typeof(ImmutableDictionary<,>),
        typeof(KeyValuePair<,>)
    ];

    private static readonly string[] RefusedEnumNamespaces =
    [
        "System.Reflection",
        "System.Runtime.Serialization",
        "System.Runtime.InteropServices",
        "System.Runtime.Loader",
        "System.Diagnostics",
        "Newtonsoft.Json",
        "ProtoBuf",
        "YamlDotNet",
        "System.Xml",
        "System.Text.Json"
    ];

    private readonly Assembly _lambdaAssembly;

    private readonly ConcurrentDictionary<(Type Type, bool AllowObject), string?> _cache = [];

    internal SerializationTypeGuard(Assembly lambdaAssembly)
    {
        _lambdaAssembly = lambdaAssembly;
    }

    #region Functionality

    /// <summary>
    /// Ensures <paramref name="type"/> is safe to deserialize into.
    /// Rejects <see cref="object"/> and any non-data type.
    /// </summary>
    internal void EnsureDeserializable(Type type)
    {
        if (Validate(type, allowObject: false) is { } reason)
        {
            throw new InvalidOperationException($"Type '{Describe(type)}' cannot be deserialized inside a lambda: {reason}");
        }
    }

    /// <summary>
    /// Ensures <paramref name="type"/> and, when <paramref name="value"/> may
    /// hold dynamically typed <see cref="object"/> slots, its runtime graph are
    /// safe to serialize.
    /// </summary>
    internal void EnsureSerializable(Type type, object? value)
    {
        if (Validate(type, allowObject: true) is { } reason)
        {
            throw new InvalidOperationException($"Type '{Describe(type)}' cannot be serialized inside a lambda: {reason}");
        }

        if (value != null)
        {
            var actual = value.GetType();

            if (actual != type && Validate(actual, allowObject: true) is { } actualReason)
            {
                throw new InvalidOperationException($"Type '{Describe(actual)}' cannot be serialized inside a lambda: {actualReason}");
            }

            if (ContainsObjectSlot(actual))
            {
                EnsureRuntimeGraph(value);
            }
        }
    }

    /// <summary>
    /// Whether <paramref name="type"/> is declared in this lambda's assembly.
    /// </summary>
    internal bool IsLambdaType(Type type) => type.Assembly == _lambdaAssembly;

    #endregion

    #region Validation

    private string? Validate(Type root, bool allowObject)
        => _cache.GetOrAdd((root, allowObject), key => Inspect(key.Type, key.AllowObject));

    private string? Inspect(Type root, bool allowObject)
    {
        var seen = new HashSet<Type>();
        var queue = new Queue<Type>();

        queue.Enqueue(root);

        while (queue.Count > 0)
        {
            if (seen.Count >= MaxVisitedTypes)
            {
                return "type graph exceeds the maximum complexity allowed for serialization.";
            }

            var current = queue.Dequeue();

            if (!seen.Add(current))
            {
                continue;
            }

            if (InspectOne(current, allowObject, queue) is { } reason)
            {
                return reason;
            }
        }

        return null;
    }

    private string? InspectOne(Type type, bool allowObject, Queue<Type> next)
    {
        if (type.IsByRef || type.IsPointer || type.IsFunctionPointer || type.IsGenericParameter)
        {
            return "pointer, by-ref and open generic types are not supported.";
        }

        if (type == typeof(object))
        {
            return allowObject ? null : "deserializing into 'object' is not allowed; use a concrete lambda type or Parse(...) (JsonData).";
        }

        if (SafeScalars.Contains(type))
        {
            return null;
        }

        if (type.IsEnum)
        {
            return IsSafeEnum(type) ? null : $"enum '{type.FullName}' is not among the enums allowed for serialization.";
        }

        if (type.IsArray)
        {
            if (type.GetArrayRank() != 1)
            {
                return "multi-dimensional arrays are not supported; use jagged arrays or lists.";
            }

            next.Enqueue(type.GetElementType()!);
            return null;
        }

        if (type.IsGenericType)
        {
            var definition = type.GetGenericTypeDefinition();

            if (definition == typeof(Nullable<>))
            {
                next.Enqueue(type.GetGenericArguments()[0]);
                return null;
            }

            if (SafeSingleCollections.Contains(definition))
            {
                next.Enqueue(type.GetGenericArguments()[0]);
                return null;
            }

            if (SafePairCollections.Contains(definition))
            {
                var args = type.GetGenericArguments();

                if (!IsSafeKey(args[0]))
                {
                    return $"dictionary key type '{Describe(args[0])}' must be a string, primitive, Guid or enum.";
                }

                next.Enqueue(args[1]);
                return null;
            }

            if (IsValueTuple(definition))
            {
                foreach (var arg in type.GetGenericArguments())
                {
                    next.Enqueue(arg);
                }

                return null;
            }
        }

        if (!IsLambdaType(type))
        {
            return "only primitives, standard collections, JsonData/XmlData and types declared by this lambda may be serialized.";
        }

        if (typeof(Delegate).IsAssignableFrom(type))
        {
            return "delegates cannot be serialized.";
        }

        if (type.BaseType is { } baseType && baseType != typeof(object) && baseType != typeof(ValueType))
        {
            if (!IsLambdaType(baseType))
            {
                return $"types inheriting from '{Describe(baseType)}' cannot be serialized.";
            }

            next.Enqueue(baseType);
        }

        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;

        foreach (var property in type.GetProperties(flags))
        {
            if (property.GetIndexParameters().Length > 0 || property.IsDefined(typeof(SerializedIgnoreAttribute), inherit: true))
            {
                continue;
            }

            next.Enqueue(property.PropertyType);
        }

        foreach (var field in type.GetFields(flags))
        {
            if (field.IsDefined(typeof(SerializedIgnoreAttribute), inherit: true))
            {
                continue;
            }

            next.Enqueue(field.FieldType);
        }

        foreach (var ctor in type.GetConstructors(BindingFlags.Public | BindingFlags.Instance))
        {
            foreach (var parameter in ctor.GetParameters())
            {
                next.Enqueue(parameter.ParameterType);
            }
        }

        return null;
    }

    /// <summary>
    /// Walks runtime values reachable through <see cref="object"/> slots so a
    /// disallowed instance (e.g. a request, server, connection or delegate)
    /// boxed into <c>object</c> or <c>Dictionary&lt;string, object?&gt;</c> is
    /// rejected before any serializer reads its getters.
    /// </summary>
    private void EnsureRuntimeGraph(object root)
    {
        var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<(object Value, int Depth)>();

        stack.Push((root, 0));

        var count = 0;

        while (stack.Count > 0)
        {
            var (current, depth) = stack.Pop();

            if (depth > SerializationBounds.MaxDepth)
            {
                throw new InvalidOperationException($"The serialized object graph exceeds the maximum allowed depth of {SerializationBounds.MaxDepth}.");
            }

            if (++count > MaxGraphValues)
            {
                throw new InvalidOperationException($"The serialized object graph exceeds the maximum inspected node limit of {MaxGraphValues}.");
            }

            var type = current.GetType();

            if (SafeScalars.Contains(type) || type.IsEnum)
            {
                if (type.IsEnum && !IsSafeEnum(type))
                {
                    throw new InvalidOperationException($"Type '{Describe(type)}' cannot be serialized inside a lambda.");
                }

                continue;
            }

            if (!type.IsValueType && !visited.Add(current))
            {
                continue;
            }

            if (Validate(type, allowObject: true) is { } reason)
            {
                throw new InvalidOperationException($"Type '{Describe(type)}' cannot be serialized inside a lambda: {reason}");
            }

            if (current is IDictionary dictionary)
            {
                foreach (DictionaryEntry entry in dictionary)
                {
                    if (entry.Value != null)
                    {
                        stack.Push((entry.Value, depth + 1));
                    }
                }

                continue;
            }

            if (current is IEnumerable enumerable)
            {
                foreach (var item in enumerable)
                {
                    if (item != null)
                    {
                        stack.Push((item, depth + 1));
                    }
                }

                continue;
            }

            if (IsLambdaType(type))
            {
                foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (property.GetIndexParameters().Length > 0 || !property.CanRead || property.IsDefined(typeof(SerializedIgnoreAttribute), inherit: true))
                    {
                        continue;
                    }

                    if (property.GetValue(current) is { } child)
                    {
                        stack.Push((child, depth + 1));
                    }
                }
            }
        }
    }

    private bool ContainsObjectSlot(Type root)
    {
        var seen = new HashSet<Type>();
        var queue = new Queue<Type>();
        queue.Enqueue(root);

        while (queue.Count > 0 && seen.Count < MaxVisitedTypes)
        {
            var type = queue.Dequeue();

            if (!seen.Add(type))
            {
                continue;
            }

            if (type == typeof(object))
            {
                return true;
            }

            if (SafeScalars.Contains(type) || type.IsEnum)
            {
                continue;
            }

            if (type.IsArray)
            {
                queue.Enqueue(type.GetElementType()!);
                continue;
            }

            if (type.IsGenericType)
            {
                foreach (var arg in type.GetGenericArguments())
                {
                    queue.Enqueue(arg);
                }
            }

            if (IsLambdaType(type))
            {
                foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (property.GetIndexParameters().Length == 0 && !property.IsDefined(typeof(SerializedIgnoreAttribute), inherit: true))
                    {
                        queue.Enqueue(property.PropertyType);
                    }
                }
            }
        }

        return false;
    }

    private bool IsSafeEnum(Type type)
    {
        if (IsLambdaType(type))
        {
            return true;
        }

        var ns = type.Namespace ?? string.Empty;

        return !RefusedEnumNamespaces.Any(prefix => ns == prefix || ns.StartsWith(prefix + ".", StringComparison.Ordinal));
    }

    private bool IsSafeKey(Type type)
    {
        if (type.IsEnum)
        {
            return IsSafeEnum(type);
        }

        return type == typeof(string) || type == typeof(Guid) || type == typeof(char) || type == typeof(bool)
            || type == typeof(byte) || type == typeof(sbyte) || type == typeof(short) || type == typeof(ushort)
            || type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong);
    }

    private static bool IsValueTuple(Type definition)
        => definition == typeof(ValueTuple<>) || definition == typeof(ValueTuple<,>) || definition == typeof(ValueTuple<,,>)
        || definition == typeof(ValueTuple<,,,>) || definition == typeof(ValueTuple<,,,,>) || definition == typeof(ValueTuple<,,,,,>)
        || definition == typeof(ValueTuple<,,,,,,>) || definition == typeof(ValueTuple<,,,,,,,>);

    private static string Describe(Type type) => type.FullName ?? type.Name;

    #endregion

}
