using System.Text;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

using GenHTTP.Lambda.Api.Databases;

namespace GenHTTP.Lambda.Services.Deployment.Compilation;

/// <summary>
/// Turns the snippet a user wrote into a compilable file.
/// </summary>
/// <remarks>
/// The snippet is parsed as a script, which lets people mix statements with
/// record and class declarations. Statements move into the body of the entry
/// method, declared types move next to it, and <c>#line</c> directives keep
/// every compiler message pointing at the line the user actually wrote.
/// Everything lands in a namespace of its own: GenHTTP generates invocation
/// code that refers to the types of a handler by their full name, and two
/// lambdas both declaring a <c>Book</c> must not collide there.
///
/// What the code reaches of the platform's - its workspace, resources,
/// secrets and database (<see cref="LambdaSurface"/>) - is generated beside
/// it as members of <c>LambdaEnvironment</c>, typed by the contracts of
/// <c>GenHTTP.Lambda.Capabilities</c>, which the lambda is compiled against;
/// the platform puts what implements them into their fields once the lambda
/// is loaded (<see cref="FieldOf"/>). Only what configures a context of Entity
/// Framework on its connection is generated as code (<see cref="ContextScaffold"/>),
/// since the contracts know nothing of Entity Framework.
/// </remarks>
internal static class SourceBuilder
{

    internal const string UserFile = "lambda.cs";

    internal const string GeneratedFile = "generated.cs";

    internal const string EntryType = "__GenHttpLambda";

    internal const string EntryMethod = "BuildAsync";

    /// <summary>
    /// The class every member of <see cref="LambdaSurface"/> is generated
    /// into, which code of the author's own reaches them through where a type
    /// of theirs has the same name.
    /// </summary>
    internal const string EnvironmentType = "LambdaEnvironment";

    /// <summary>
    /// The field of the generated scope the platform puts what configures a
    /// context of Entity Framework on the lambda's connection into, once the
    /// lambda is loaded - what <c>UseDatabase</c> calls.
    /// </summary>
    internal const string ContextSource = "_context";

    /// <summary>
    /// Holds what every file of a lambda may name without qualifying it.
    /// </summary>
    /// <remarks>
    /// Imported into every file with a using static, so Workspace means the
    /// same thing in a type in Store.cs as it does in the top-level code of
    /// lambda.cs - it used to exist only there, and the first thing an agent
    /// writes is a store class in a file of its own that calls Workspace and
    /// fails to compile. Resources is here too; Assets, its name before, stays
    /// out: GenHTTP.Modules.Files, which every lambda imports, has a type of
    /// that name, and a using static member and an imported type sharing a
    /// name is an ambiguity the compiler refuses.
    ///
    /// A type of the author's own of one of these names is found before them,
    /// since what a namespace declares comes before what is imported into it:
    /// code written while the platform did not have the name goes on meaning
    /// what it meant, and its author reaches the platform's through
    /// <c>LambdaEnvironment</c>.
    /// </remarks>
    internal const string ScopeType = "__LambdaScope";

    internal static CSharpParseOptions ScriptOptions { get; } = new(LanguageVersion.Latest, DocumentationMode.None, SourceCodeKind.Script);

    internal static CSharpParseOptions RegularOptions { get; } = new(LanguageVersion.Latest, DocumentationMode.None);

    #region Functionality

    /// <summary>
    /// Parses the snippet the way the user wrote it, so diagnostics and the
    /// code guard can work on the original line numbers.
    /// </summary>
    internal static SyntaxTree ParseSnippet(string code) => CSharpSyntaxTree.ParseText(code, ScriptOptions, UserFile);

    /// <summary>
    /// Parses a file that is not the snippet: ordinary C#, holding types.
    /// </summary>
    internal static SyntaxTree ParseFile(string code, string name) => CSharpSyntaxTree.ParseText(code, RegularOptions, name);

    /// <summary>
    /// Puts one of the other files into the namespace the snippet lives in, so
    /// its types are reachable from the snippet without a using.
    /// </summary>
    /// <remarks>
    /// The imports every lambda gets are repeated here rather than made global:
    /// a global using would have to be emitted once, and each file is its own
    /// compilation unit so there is no single place that is. Line directives
    /// carry the file's own name, which is what a diagnostic then reports.
    /// </remarks>
    /// <param name="imports">What every file of the lambda imports, see <see cref="ModuleCatalog.Imports"/></param>
    internal static SyntaxTree WrapFile(SyntaxTree file, string scope, string name, IReadOnlyList<string> imports)
    {
        var root = (CompilationUnitSyntax)file.GetRoot();

        var text = file.GetText();

        var builder = new StringBuilder();

        foreach (var import in imports)
        {
            builder.AppendLine($"using {import};");
        }

        AppendUsings(builder, text, root, name);

        builder.AppendLine($"using static {scope}.{ScopeType};");

        builder.AppendLine();
        builder.AppendLine($"namespace {scope};");
        builder.AppendLine();

        foreach (var member in root.Members)
        {
            AppendFrom(builder, text, member, name);
        }

        builder.AppendLine("#line default");

        return CSharpSyntaxTree.ParseText(builder.ToString(), RegularOptions, $"{name}.generated.cs");
    }

    /// <summary>
    /// Wraps the parsed snippet into the file that is handed to the compiler.
    /// </summary>
    /// <param name="snippet">The parsed snippet of the user</param>
    /// <param name="scope">The namespace everything generated for this lambda lives in</param>
    /// <param name="members">What the code reaches of the platform's by name, see <see cref="LambdaSurface"/></param>
    /// <param name="imports">What every file of the lambda imports, see <see cref="ModuleCatalog.Imports"/></param>
    internal static SyntaxTree Wrap(SyntaxTree snippet, string scope, IReadOnlyList<LambdaMember> members, IReadOnlyList<string> imports)
    {
        var root = (CompilationUnitSyntax)snippet.GetRoot();

        var text = snippet.GetText();

        var statements = new List<MemberDeclarationSyntax>();
        var types = new List<MemberDeclarationSyntax>();

        foreach (var member in root.Members)
        {
            // types live next to the entry point, everything else (statements,
            // script level fields and methods) becomes part of its body
            (member is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax ? types : statements).Add(member);
        }

        var builder = new StringBuilder();

        foreach (var import in imports)
        {
            builder.AppendLine($"using {import};");
        }

        AppendUsings(builder, text, root, UserFile);

        // types declared in lambda.cs sit outside the entry class, so they
        // need the import as much as the other files do
        builder.AppendLine($"using static {scope}.{ScopeType};");

        builder.AppendLine();
        builder.AppendLine($"namespace {scope};");
        builder.AppendLine();
        AppendEnvironment(builder, members);

        builder.AppendLine();
        builder.AppendLine($"internal static class {ScopeType}");
        builder.AppendLine("{");

        // all of them, so they mean the same in every file - but not members
        // of the entry class but for the two below: a class of the author's
        // own called Database or Resources is common enough, and should mean
        // the same in lambda.cs as in every other file, and the same as it
        // did before the platform had either
        foreach (var member in members)
        {
            builder.AppendLine($"    internal static {TypeName(member.Contract)} {member.Name} => {EnvironmentType}.{member.Name};");
        }

        // what configures a context of Entity Framework on the connection,
        // where there is a database to connect to
        if (members.Any(m => m.Name == LambdaSurface.Database))
        {
            builder.AppendLine();
            builder.AppendLine(ContextScaffold.Code);
        }

        builder.AppendLine("}");
        builder.AppendLine();
        builder.AppendLine($"internal static class {EntryType}");
        builder.AppendLine("{");

        foreach (var member in members.Where(m => m.Name is LambdaSurface.Workspace or LambdaSurface.Secret))
        {
            builder.AppendLine($"    private static {TypeName(member.Contract)} {member.Name} => {EnvironmentType}.{member.Name};");
        }

        if (members.FirstOrDefault(m => m.Name == LambdaSurface.Resources) is { } resources)
        {
            builder.AppendLine($"    private static {TypeName(resources.Contract)} {LambdaSurface.Assets} => {EnvironmentType}.{LambdaSurface.Resources};");
        }

        builder.AppendLine();
        builder.AppendLine($"    internal static async global::System.Threading.Tasks.Task<object> {EntryMethod}()");
        builder.AppendLine("    {");

        foreach (var member in statements)
        {
            Append(builder, text, member);
        }

        builder.AppendLine("#line default");
        builder.AppendLine("    }");
        builder.AppendLine("}");

        foreach (var member in types)
        {
            AppendType(builder, text, member);
        }

        builder.AppendLine("#line default");

        return CSharpSyntaxTree.ParseText(builder.ToString(), RegularOptions, GeneratedFile);
    }

    /// <summary>
    /// The field of <c>LambdaEnvironment</c> the platform puts what implements
    /// a member into, once the lambda is loaded.
    /// </summary>
    /// <remarks>
    /// Private, so the code of the lambda cannot name it, and reaching it any
    /// other way needs reflection, which the code guard refuses.
    /// </remarks>
    internal static string FieldOf(LambdaMember member) => $"_{char.ToLowerInvariant(member.Name[0])}{member.Name[1..]}";

    /// <summary>
    /// The class the members are generated into: a field each, which the
    /// platform fills, and a property typed by its contract.
    /// </summary>
    /// <remarks>
    /// A member is not available until the platform has filled its field -
    /// it is not, where the code is only checked, and is again once the
    /// platform it ran in is gone - and says so, rather than handing out
    /// nothing to fail on further down.
    /// </remarks>
    private static void AppendEnvironment(StringBuilder builder, IReadOnlyList<LambdaMember> members)
    {
        builder.AppendLine($"internal static class {EnvironmentType}");
        builder.AppendLine("{");

        foreach (var member in members)
        {
            var type = TypeName(member.Contract);

            builder.AppendLine($"    private static {type} {FieldOf(member)} = null;");
            builder.AppendLine();
            builder.AppendLine($"    internal static {type} {member.Name} => {FieldOf(member)} ?? throw new global::System.InvalidOperationException({Literal($"{member.Name} is not available here: this lambda is not running.")});");
            builder.AppendLine();
        }

        // what they were called before, which code written then still says
        if (members.FirstOrDefault(m => m.Name == LambdaSurface.Resources) is { } resources)
        {
            builder.AppendLine($"    internal static {TypeName(resources.Contract)} {LambdaSurface.Assets} => {LambdaSurface.Resources};");
        }

        builder.AppendLine("}");
    }

    /// <summary>
    /// How generated code names a type, wherever it is used: in full, from
    /// the global namespace, generic arguments included.
    /// </summary>
    internal static string TypeName(Type type)
    {
        if (!type.IsGenericType)
        {
            return $"global::{type.FullName!.Replace('+', '.')}";
        }

        var definition = type.GetGenericTypeDefinition().FullName!;

        var name = definition[..definition.IndexOf('`')].Replace('+', '.');

        return $"global::{name}<{string.Join(", ", type.GetGenericArguments().Select(TypeName))}>";
    }

    /// <summary>
    /// Copies one member over verbatim, prefixed by the line directive that
    /// maps it back onto the snippet.
    /// </summary>
    private static void Append(StringBuilder builder, SourceText text, SyntaxNode member)
        => Append(builder, text, member.Span, text.ToString(member.Span), UserFile);

    /// <summary>
    /// Copies a member of one of the other files over, mapped onto that file.
    /// </summary>
    /// <summary>
    /// Copies the imports of the author over where they wrote them, so what
    /// the compiler and the code guard say of one is said of their line.
    /// </summary>
    /// <remarks>
    /// The scaffolding that follows is mapped back to nothing, so it is not
    /// taken for what the author wrote (<see cref="CodeReach.IsWritten"/>).
    /// </remarks>
    private static void AppendUsings(StringBuilder builder, SourceText text, CompilationUnitSyntax root, string file)
    {
        if (root.Usings.Count == 0)
        {
            return;
        }

        foreach (var import in root.Usings)
        {
            AppendFrom(builder, text, import, file);
        }

        builder.AppendLine("#line default");
    }

    private static void AppendFrom(StringBuilder builder, SourceText text, SyntaxNode member, string file)
        => Append(builder, text, member.Span, text.ToString(member.Span), file);

    private static void Append(StringBuilder builder, SourceText text, TextSpan span, string content, string file)
    {
        var start = text.Lines.GetLinePosition(span.Start);

        builder.AppendLine($"#line {start.Line + 1} \"{file}\"");

        // the span starts at the first token, so the indentation of the first
        // line has to be restored to keep the columns of the messages correct
        builder.Append(' ', start.Character);
        builder.AppendLine(content);
    }

    /// <summary>
    /// Copies a declared type over, made public on the way.
    /// </summary>
    /// <remarks>
    /// GenHTTP generates invocation code into an assembly of its own, so every
    /// type that shows up in the signature of a handler has to be visible from
    /// the outside. The keyword goes on a line of its own ahead of the line
    /// directive, and a narrower one that is already there is blanked out
    /// rather than removed - both so that the positions the compiler reports
    /// keep matching the snippet character for character. Attributes come
    /// first, each part with the directive of where it starts.
    /// </remarks>
    private static void AppendType(StringBuilder builder, SourceText text, MemberDeclarationSyntax member)
    {
        var accessibility = member.Modifiers.Where(IsAccessibility).ToList();

        if (accessibility.Any(m => m.IsKind(SyntaxKind.PublicKeyword)))
        {
            Append(builder, text, member);
            return;
        }

        var span = member.Span;

        // the keyword goes after the attributes, where it may stand
        if (member.AttributeLists.Count > 0)
        {
            var rest = member.AttributeLists.Last().GetLastToken().GetNextToken().SpanStart;

            Append(builder, text, TextSpan.FromBounds(span.Start, rest), text.ToString(TextSpan.FromBounds(span.Start, rest)), UserFile);

            span = TextSpan.FromBounds(rest, span.End);
        }

        builder.AppendLine("public");

        var content = text.ToString(span).ToCharArray();

        foreach (var modifier in accessibility)
        {
            for (var i = 0; i < modifier.Span.Length; i++)
            {
                content[modifier.SpanStart - span.Start + i] = ' ';
            }
        }

        Append(builder, text, span, new string(content), UserFile);
    }

    private static bool IsAccessibility(SyntaxToken token) => token.Kind() is SyntaxKind.PublicKeyword
        or SyntaxKind.InternalKeyword or SyntaxKind.PrivateKeyword or SyntaxKind.ProtectedKeyword or SyntaxKind.FileKeyword;

    internal static string Literal(string value) => SyntaxFactory.Literal(value).ToFullString();

    #endregion

}
