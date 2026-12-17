using GenHTTP.Lambda.Services.Deployment.Model;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GenHTTP.Lambda.Services.Deployment.Compilation;

/// <summary>
/// The pass of the code guard that refuses the features of C# not available
/// on this platform, wherever they are written: preprocessor directives,
/// unsafe code and pointers, <c>stackalloc</c>, <c>fixed</c>, <c>extern</c>,
/// <c>__arglist</c> and its kin, <c>using</c> aliases and <c>using static</c>,
/// and attributes of the assembly or the module.
/// </summary>
/// <remarks>
/// None of them is needed to write a lambda, and each widens what the guard
/// would have to understand: a directive decides what is compiled and where
/// the compiler says it is, an alias or a <c>using static</c> names a type
/// without writing it, an attribute of the assembly changes how all of it is
/// loaded. So they are refused for what they are, before anything is
/// compiled, rather than judged for what they would reach. What a feature is
/// is the syntax the parser read - a keyword or a construct, never a name
/// somebody may also declare - so it cannot be spelled around.
///
/// <c>dynamic</c> is no keyword, but a type a name may stand for: it is
/// refused on what the code resolves to (<see cref="HostGuard"/>), in the
/// words of this pass.
/// </remarks>
internal static class FeatureGuard
{

    #region Alternatives

    private const string Pointers = "use arrays, Span<T> and ref instead";

    private const string Directives = "the code is compiled as it is written";

    #endregion

    #region Functionality

    /// <summary>
    /// Inspects a parsed file of the lambda as it is written and returns a
    /// refusal for every feature in it that is not available.
    /// </summary>
    internal static IReadOnlyList<CompilationDiagnostic> Inspect(SyntaxNode root)
    {
        var findings = new List<CompilationDiagnostic>();

        foreach (var trivia in root.DescendantTrivia(descendIntoTrivia: true))
        {
            if (trivia.IsDirective && trivia.GetStructure() is DirectiveTriviaSyntax directive)
            {
                var (name, instead) = Directive(directive);

                findings.Add(Refuse(name, instead, trivia.GetLocation()));
            }
        }

        foreach (var node in root.DescendantNodesAndSelf())
        {
            if (Construct(node) is var (name, instead))
            {
                findings.Add(Refuse(name, instead, node.GetLocation()));
            }
        }

        foreach (var token in root.DescendantTokens())
        {
            if (Keyword(token) is var (name, instead))
            {
                findings.Add(Refuse(name, instead, token.GetLocation()));
            }
        }

        return findings;
    }

    /// <summary>
    /// How a feature that is not available is refused: what it is, that this
    /// platform does not have it, and what to write instead where there is
    /// something.
    /// </summary>
    internal static string Message(string feature, string? instead)
        => instead != null ? $"{feature} is not available on this platform - {instead}." : $"{feature} is not available on this platform.";

    #endregion

    #region Features

    private static (string Name, string? Instead) Directive(DirectiveTriviaSyntax directive) => directive switch
    {
        RegionDirectiveTriviaSyntax or EndRegionDirectiveTriviaSyntax
            => ($"'#{Name(directive)}'", "group code into types and files instead"),
        NullableDirectiveTriviaSyntax
            => ("'#nullable'", "nullable annotations (string?) are on in every lambda, so remove the directive"),
        PragmaWarningDirectiveTriviaSyntax or PragmaChecksumDirectiveTriviaSyntax
            => ("'#pragma'", "a warning does not keep code from going online, so remove the directive"),
        IfDirectiveTriviaSyntax or ElifDirectiveTriviaSyntax or ElseDirectiveTriviaSyntax or EndIfDirectiveTriviaSyntax
            or DefineDirectiveTriviaSyntax or UndefDirectiveTriviaSyntax
            => ($"'#{Name(directive)}'", $"{Directives}, so keep the code that is meant and remove the rest"),
        ReferenceDirectiveTriviaSyntax
            => ("'#r'", "what a lambda may use is referenced already"),
        LoadDirectiveTriviaSyntax
            => ("'#load'", "every .cs file of the version is compiled together"),
        ShebangDirectiveTriviaSyntax
            => ("'#!'", null),
        IgnoredDirectiveTriviaSyntax
            => ("'#:'", "what a lambda may use is referenced already"),
        _ => ($"'#{Name(directive)}'", Directives)
    };

    private static (string Name, string? Instead)? Construct(SyntaxNode node) => node switch
    {
        UsingDirectiveSyntax { Alias: not null }
            => ("A 'using' alias", "import the namespace with 'using' and write the name of the type, or write it with its namespace (System.Net.Http.HttpClient) where two namespaces have a type of that name"),
        UsingDirectiveSyntax @using when !@using.StaticKeyword.IsKind(SyntaxKind.None)
            => ("'using static'", "write the type before its member (Math.Max); Database, Workspace, Secret, Resources, Serializer and the members of a capability are there in every file without it"),
        ExternAliasDirectiveSyntax
            => ("'extern alias'", null),
        UnsafeStatementSyntax
            => ("Unsafe code", Pointers),
        FixedStatementSyntax
            => ("'fixed'", Pointers),
        PointerTypeSyntax
            => ("A pointer", Pointers),
        FunctionPointerTypeSyntax
            => ("A function pointer", "use a delegate (Func<T>, Action<T>) instead"),
        StackAllocArrayCreationExpressionSyntax or ImplicitStackAllocArrayCreationExpressionSyntax
            => ("'stackalloc'", "use an array (new byte[n]) instead"),
        PrefixUnaryExpressionSyntax unary when unary.IsKind(SyntaxKind.AddressOfExpression) || unary.IsKind(SyntaxKind.PointerIndirectionExpression)
            => ("A pointer", Pointers),
        MemberAccessExpressionSyntax access when access.IsKind(SyntaxKind.PointerMemberAccessExpression)
            => ("A pointer", Pointers),
        AttributeListSyntax { Target: { } target } when target.Identifier.IsKind(SyntaxKind.AssemblyKeyword) || target.Identifier.IsKind(SyntaxKind.ModuleKeyword)
            => ($"An attribute of the {target.Identifier.ValueText}", "a lambda is compiled into an assembly of the platform's, which it does not describe"),
        _ => null
    };

    private static (string Name, string? Instead)? Keyword(SyntaxToken token) => token.Kind() switch
    {
        // as a modifier: what is inside an unsafe block is refused with it
        SyntaxKind.UnsafeKeyword when token.Parent is not UnsafeStatementSyntax
            => ("Unsafe code", Pointers),
        SyntaxKind.ExternKeyword when token.Parent is not ExternAliasDirectiveSyntax
            => ("An 'extern' member", null),
        // a buffer of a fixed size in a struct
        SyntaxKind.FixedKeyword when token.Parent is not FixedStatementSyntax
            => ("A 'fixed' buffer", "use an array instead"),
        SyntaxKind.ArgListKeyword
            => ("'__arglist'", "use 'params' instead"),
        SyntaxKind.MakeRefKeyword or SyntaxKind.RefTypeKeyword or SyntaxKind.RefValueKeyword
            => ($"'{token.Text}'", "use a generic method or 'ref' instead"),
        _ => null
    };

    private static string Name(DirectiveTriviaSyntax directive) => directive.DirectiveNameToken.ValueText;

    #endregion

    #region Helpers

    /// <remarks>
    /// The file is named where it is not the snippet, whose name the platform
    /// gives it: a refusal points at what the author wrote, in the file they
    /// wrote it in.
    /// </remarks>
    private static CompilationDiagnostic Refuse(string feature, string? instead, Location location)
    {
        var span = location.GetLineSpan();

        var position = span.StartLinePosition;

        return new CompilationDiagnostic("Error", "LAMBDA0001", Message(feature, instead), position.Line + 1, position.Character + 1,
                                         string.IsNullOrEmpty(span.Path) ? null : span.Path);
    }

    #endregion

}
