using System.Text.Json;

using GenHTTP.Lambda.Services.Meta;

namespace GenHTTP.Lambda.Rest.Infrastructure;

/// <summary>
/// The values of a row as a request sends them, as the database service
/// takes them: a text, a whole number, a number, a truth or nothing.
/// </summary>
/// <remarks>
/// A whole number stays one, so a key read as a number finds its row in a
/// column that holds numbers; what does not fit a long is a number with a
/// point. A text is the database's to read as its column's type.
/// </remarks>
internal static class RowValues
{

    public static IReadOnlyDictionary<string, object?> Of(Dictionary<string, JsonElement>? values)
        => (values ?? []).ToDictionary(p => p.Key, p => Read(p.Key, p.Value), StringComparer.Ordinal);

    private static object? Read(string column, JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        JsonValueKind.String => value.GetString(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number => value.TryGetInt64(out var whole) ? whole : value.GetDouble(),
        _ => throw LambdaException.Invalid($"The value of '{column}' is a text, a number, true, false or null.")
    };

}
