using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// The names code writes, as the compiler reads them: what is named by itself,
/// and every dotted name it writes - comments and strings left out, what is
/// written inside an interpolated string read.
/// </summary>
/// <remarks>
/// Read off the parsed tree, nothing bound: a file that does not compile has
/// its names read as well. The lexer alone would not do - it hands over an
/// interpolated string as one token, and <c>$"{await Orders.CountAsync()}"</c>
/// would name nothing. Each file is read by itself, so a comment or a string
/// left open at the end of one does not take in the next.
/// </remarks>
internal sealed class CodeNames
{
    private static readonly CSharpParseOptions Options = new(LanguageVersion.Preview);

    private readonly HashSet<string> _free = new(StringComparer.Ordinal);

    private readonly HashSet<string> _dotted = new(StringComparer.Ordinal);

    #region Initialization

    private CodeNames(string text)
    {
        Text = text;
    }

    /// <summary>
    /// Reads the names of the given files of code.
    /// </summary>
    public static CodeNames Of(IReadOnlyList<string> files)
    {
        var names = new CodeNames(string.Join('\n', files));

        foreach (var file in files)
        {
            names.Read(CSharpSyntaxTree.ParseText(file, Options).GetRoot().DescendantTokens().ToList());
        }

        return names;
    }

    private void Read(List<SyntaxToken> tokens)
    {
        for (var i = 0; i < tokens.Count; i++)
        {
            if (!tokens[i].IsKind(SyntaxKind.IdentifierToken) || tokens[i].IsMissing || (i > 0 && tokens[i - 1].IsKind(SyntaxKind.DotToken)))
            {
                continue;
            }

            // named by itself - Workspace, not context.Workspace - or after
            // an alias, as global::Acme.Orders
            _free.Add(tokens[i].ValueText);

            var dotted = tokens[i].ValueText;

            _dotted.Add(dotted);

            for (var j = i + 2; j < tokens.Count && tokens[j - 1].IsKind(SyntaxKind.DotToken) && tokens[j].IsKind(SyntaxKind.IdentifierToken); j += 2)
            {
                dotted += "." + tokens[j].ValueText;

                _dotted.Add(dotted);
            }
        }
    }

    #endregion

    #region Get-/Setters

    /// <summary>
    /// The code as it was written, every file of it.
    /// </summary>
    public string Text { get; }

    #endregion

    #region Functionality

    /// <summary>
    /// Whether the code names this by itself - not as a member of something
    /// else.
    /// </summary>
    public bool Names(string name) => _free.Contains(name);

    /// <summary>
    /// Whether the code names this namespace, or something in it, by its
    /// whole name.
    /// </summary>
    public bool NamesWithin(string @namespace)
        => _dotted.Contains(@namespace) || _dotted.Any(d => d.Length > @namespace.Length && d[@namespace.Length] == '.' && d.StartsWith(@namespace, StringComparison.Ordinal));

    #endregion

}
