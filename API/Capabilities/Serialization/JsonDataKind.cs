namespace GenHTTP.Lambda.Capabilities.Serialization;

/// <summary>
/// The kind of value held by a <see cref="JsonData"/> node.
/// </summary>
public enum JsonDataKind
{
    /// <summary>JSON <c>null</c>.</summary>
    Null = 0,

    /// <summary>JSON <c>true</c> or <c>false</c>.</summary>
    Boolean = 1,

    /// <summary>A JSON numeric literal.</summary>
    Number = 2,

    /// <summary>A JSON string value.</summary>
    String = 3,

    /// <summary>A JSON array of child values.</summary>
    Array = 4,

    /// <summary>A JSON object mapping property names to child values.</summary>
    Object = 5
}
