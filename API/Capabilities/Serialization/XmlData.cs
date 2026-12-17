using System;
using System.Collections.Generic;
using System.Linq;

namespace GenHTTP.Lambda.Capabilities.Serialization;

/// <summary>
/// An immutable, safe XML element tree produced by <see cref="IXmlSerializer.Parse(string, XmlOptions?)"/>
/// or constructed in code and formatted via <see cref="IXmlSerializer.Format"/>.
/// </summary>
/// <remarks>
/// Gives lambdas full read and write access to XML documents (RSS, Atom,
/// Sitemaps, SVG, configuration) without exposing <c>System.Xml</c> readers,
/// resolvers or DTD machinery.
/// </remarks>
public sealed class XmlData
{
    private static readonly IReadOnlyDictionary<string, string> EmptyAttributes = new Dictionary<string, string>(StringComparer.Ordinal);

    private static readonly IReadOnlyList<XmlData> EmptyElements = Array.Empty<XmlData>();

    #region Get-/Setters

    /// <summary>The local name of the XML element.</summary>
    public string Name { get; }

    /// <summary>The optional XML namespace URI of the element.</summary>
    public string? Namespace { get; }

    /// <summary>The text content of the element, or <c>null</c> when none.</summary>
    public string? Value { get; }

    /// <summary>The element's attributes keyed by local name.</summary>
    public IReadOnlyDictionary<string, string> Attributes { get; }

    /// <summary>The element's direct child elements in document order.</summary>
    public IReadOnlyList<XmlData> Elements { get; }

    #endregion

    #region Initialization

    /// <summary>Creates an immutable XML element node.</summary>
    /// <param name="name">Local element name (non-empty)</param>
    /// <param name="value">Optional text content</param>
    /// <param name="attributes">Optional attributes keyed by local name</param>
    /// <param name="elements">Optional child elements</param>
    /// <param name="namespace">Optional XML namespace URI</param>
    public XmlData(string name, string? value = null, IReadOnlyDictionary<string, string>? attributes = null,
                   IReadOnlyList<XmlData>? elements = null, string? @namespace = null)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("An XML element name must not be empty.", nameof(name));
        }

        Name = name;
        Namespace = string.IsNullOrEmpty(@namespace) ? null : @namespace;
        Value = value;
        Attributes = attributes is { Count: > 0 } ? new Dictionary<string, string>(attributes, StringComparer.Ordinal) : EmptyAttributes;
        Elements = elements is { Count: > 0 } ? [.. elements] : EmptyElements;
    }

    #endregion

    #region Functionality

    /// <summary>Returns the value of the named attribute, or <c>null</c> if absent.</summary>
    public string? Attribute(string name)
        => name != null && Attributes.TryGetValue(name, out var value) ? value : null;

    /// <summary>Returns the first direct child element with the given local name, or <c>null</c>.</summary>
    public XmlData? Element(string name)
        => Elements.FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.Ordinal));

    /// <summary>Returns all direct child elements with the given local name.</summary>
    public IReadOnlyList<XmlData> ElementsNamed(string name)
        => [.. Elements.Where(e => string.Equals(e.Name, name, StringComparison.Ordinal))];

    /// <summary>Enumerates all descendant elements in document order, optionally filtered by local name.</summary>
    public IEnumerable<XmlData> Descendants(string? name = null)
    {
        var stack = new Stack<XmlData>();

        for (var i = Elements.Count - 1; i >= 0; i--)
        {
            stack.Push(Elements[i]);
        }

        while (stack.Count > 0)
        {
            var current = stack.Pop();

            if (name == null || string.Equals(current.Name, name, StringComparison.Ordinal))
            {
                yield return current;
            }

            for (var i = current.Elements.Count - 1; i >= 0; i--)
            {
                stack.Push(current.Elements[i]);
            }
        }
    }

    #endregion

}
