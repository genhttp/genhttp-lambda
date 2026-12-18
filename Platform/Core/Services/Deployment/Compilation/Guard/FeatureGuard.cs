using GenHTTP.Lambda.Services.Deployment.Model;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GenHTTP.Lambda.Services.Deployment.Compilation;

/// <summary>
/// The pass of the code guard that refuses the features of C# not available
/// on this platform, wherever they are written: preprocessor directives,
/// unsafe code and pointers, <c>stackalloc</c>, <c>fixed</c>, <c>extern</c>,
/// <c>__arglist</c> and its kin, <c>using</c> aliases, <c>using static</c>
/// and <c>global using</c>, attributes of the assembly or the module - and
/// what the platform cannot compile as a project would: a namespace in
/// lambda.cs, and one named after a namespace the lambda compiles against.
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
///
/// A <c>global using</c> is refused since every file of a lambda is compiled
/// inside a namespace of its own, which no global using can stand in - it
/// could never name a namespace the lambda declares. Namespaces of the
/// lambda's are kept below that one (<see cref="SourceBuilder"/>), where one
/// named <c>System</c> would hide the namespace of that name from all the
/// code inside: in a project it would merge with it, so the code that builds
/// there would not compile here, and is refused for what it is instead.
/// </remarks>
internal static class FeatureGuard
{

    /// <summary>
    /// The namespaces at the top of what lambdas compile against, which a
    /// namespace of the lambda's must not be named after.
    /// </summary>
    private static readonly Lazy<HashSet<string>> Roots = new(FindRoots, LazyThreadSafetyMode.ExecutionAndPublication);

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
        UsingDirectiveSyntax @using when @using.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword)
            => ("'global using'", "write the using at the top of each file that needs it; the GenHTTP modules and what lambdas use most are imported in every file already (Platform/Usings.cs in a clone)"),
        BaseNamespaceDeclarationSyntax when node.SyntaxTree.FilePath == SourceBuilder.UserFile
            => ("A namespace in lambda.cs", "its code is the body of a method, BuildAsync() of Project.cs in a clone: declare the namespace in a file of its own and import it with a using"),
        BaseNamespaceDeclarationSyntax { Parent: CompilationUnitSyntax } space when Roots.Value.Contains(First(space.Name))
            => ($"A namespace named '{First(space.Name)}'", $"the lambda's namespaces are kept below one of its own, where it would hide the namespace '{First(space.Name)}' from the code: name it after the app (Shelf.Models)"),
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

    /// <summary>
    /// The outermost name of a namespace's: <c>Shelf</c> of <c>Shelf.Models</c>.
    /// </summary>
    private static string First(NameSyntax name) => name switch
    {
        QualifiedNameSyntax qualified => First(qualified.Left),
        AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        _ => name.ToString()
    };

    private static HashSet<string> FindRoots()
        => [.. CSharpCompilation.Create("namespaces", references: ReferenceProvider.Resolve()).GlobalNamespace.GetNamespaceMembers().Select(n => n.Name)];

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
