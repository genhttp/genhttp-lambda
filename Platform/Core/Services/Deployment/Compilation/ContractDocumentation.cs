using System.Globalization;
using System.Xml.Linq;

using Microsoft.CodeAnalysis;

namespace GenHTTP.Lambda.Services.Deployment.Compilation;

/// <summary>
/// The documentation of the contracts a lambda is compiled against, as the
/// compiler hands it to the editor: what a hover over <c>Workspace.ReadTextAsync</c>
/// says, and what a completion explains.
/// </summary>
/// <remarks>
/// Read from the file the compiler writes beside the assembly, once, by the
/// ids it gives every member. Roslyn's own reader of that file comes with its
/// workspaces, which the platform has no other use for.
/// </remarks>
internal sealed class ContractDocumentation : DocumentationProvider
{
    private readonly string _file;

    private readonly Dictionary<string, string> _members;

    private ContractDocumentation(string file, Dictionary<string, string> members)
    {
        _file = file;
        _members = members;
    }

    #region Functionality

    /// <summary>
    /// The documentation in the given file - or nothing where it cannot be
    /// read, which leaves the editor without it and nothing else.
    /// </summary>
    internal static ContractDocumentation? Read(string file)
    {
        try
        {
            var members = XDocument.Load(file)
                                   .Descendants("member")
                                   .Where(m => m.Attribute("name") != null)
                                   .GroupBy(m => m.Attribute("name")!.Value, StringComparer.Ordinal)
                                   .ToDictionary(g => g.Key, g => g.First().ToString(SaveOptions.DisableFormatting), StringComparer.Ordinal);

            return new ContractDocumentation(file, members);
        }
        catch (Exception)
        {
            return null;
        }
    }

    protected override string? GetDocumentationForSymbol(string documentationMemberID, CultureInfo preferredCulture, CancellationToken cancellationToken = default)
        => _members.GetValueOrDefault(documentationMemberID);

    public override bool Equals(object? obj) => obj is ContractDocumentation other && other._file == _file;

    public override int GetHashCode() => _file.GetHashCode(StringComparison.Ordinal);

    #endregion

}
