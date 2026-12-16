using System.Collections.Concurrent;
using System.Reflection;

using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Capabilities;
using GenHTTP.Lambda.Services.Deployment.Model;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GenHTTP.Lambda.Services.Deployment.Compilation;

/// <summary>
/// Says what code that does not compile needs, where what it names belongs
/// to a capability the lambda may not use.
/// </summary>
/// <remarks>
/// Read off what the compiler reports rather than looked for in the code: a
/// type of the author's own called <c>Database</c> compiles where the
/// capability does not, and only a name the compiler could not find is one
/// the capability would have had. What is told is what the capability is and
/// how a lambda comes to have it - not more of the compiler's words about a
/// name that is missing on purpose.
/// </remarks>
internal static class WithheldDiagnostics
{
    /// <summary>
    /// The id of an error about a capability the lambda may not use, so the
    /// editor and an agent can tell it from the rest.
    /// </summary>
    internal const string Id = "LAMBDA0004";

    /// <summary>
    /// The names of the types the assemblies of a capability export, read
    /// once per assembly: only where code did not compile.
    /// </summary>
    private static readonly ConcurrentDictionary<string, IReadOnlyList<(string Namespace, string Name)>> Exported = [];

    #region Functionality

    /// <summary>
    /// Refuses explicit <c>using</c> directives or qualified names targeting a
    /// namespace of a withheld capability (such as <c>GenHTTP.Lambda.Capabilities.Agent</c>,
    /// whose assembly is still referenced for <c>ILambdaResources</c>).
    /// </summary>
    internal static IReadOnlyList<CompilationDiagnostic> InspectNamespaces(SyntaxNode root, CapabilityGate gate)
    {
        if (gate.Withheld.Count == 0)
        {
            return [];
        }

        var granted = gate.Namespaces.ToHashSet(StringComparer.Ordinal);
        var rootNamespace = typeof(ILambdaResources).Namespace ?? string.Empty;

        var forbidden = gate.Withheld
                            .SelectMany(c => c.Compilation.Namespaces.Select(ns => (Namespace: ns, Capability: c)))
                            .Where(x => x.Namespace != rootNamespace && !granted.Contains(x.Namespace))
                            .ToList();

        if (forbidden.Count == 0)
        {
            return [];
        }

        var findings = new List<CompilationDiagnostic>();

        void Report(SyntaxNode node, string text, ICapability capability)
        {
            var span = node.GetLocation().GetMappedLineSpan();
            var file = !string.IsNullOrEmpty(span.Path) ? span.Path : SourceBuilder.UserFile;

            findings.Add(new CompilationDiagnostic("Error", Id, Describe(text, capability),
                                                   span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1, file));
        }

        foreach (var directive in root.DescendantNodes().OfType<UsingDirectiveSyntax>())
        {
            if (directive.Name is { } nameNode)
            {
                var text = nameNode.ToString();

                if (forbidden.FirstOrDefault(f => text == f.Namespace || text.StartsWith(f.Namespace + ".", StringComparison.Ordinal)) is { Capability: not null } hit)
                {
                    Report(nameNode, text, hit.Capability);
                }
            }
        }

        foreach (var qualified in root.DescendantNodes().OfType<QualifiedNameSyntax>())
        {
            // Inspect only outermost qualified names outside using directives so each reference reports once.
            if (qualified.Parent is QualifiedNameSyntax or UsingDirectiveSyntax)
            {
                continue;
            }

            var text = qualified.ToString();

            if (forbidden.FirstOrDefault(f => text == f.Namespace || text.StartsWith(f.Namespace + ".", StringComparison.Ordinal)) is { Capability: not null } hit)
            {
                Report(qualified, text, hit.Capability);
            }
        }

        return findings;
    }

    /// <summary>
    /// What the lambda is told for an error, where it is about a capability it
    /// may not use, or nothing.
    /// </summary>
    /// <remarks>
    /// A type written out in full whose assembly is withheld is one the
    /// compiler finds forwarded to an assembly it was not given (CS1069).
    /// </remarks>
    internal static string? Explain(Diagnostic diagnostic, CapabilityGate gate)
    {
        if (gate.Withheld.Count == 0 || diagnostic.Id is not ("CS0103" or "CS0246" or "CS0234" or "CS1069") || Named(diagnostic) is not { } name)
        {
            return null;
        }

        if (gate.Withheld.FirstOrDefault(c => c.Compilation.Binding?.MemberName == name.Simple) is { } member)
        {
            return Describe(name.Simple, member);
        }

        if (gate.Withheld.FirstOrDefault(c => c.Compilation.Namespaces.Any(n => Within(name.Full, n))) is { } space)
        {
            return Describe(name.Full, space);
        }

        return gate.Withheld.FirstOrDefault(c => ExportsType(c, name.Simple)) is { } type ? Describe(name.Simple, type) : null;
    }

    /// <summary>
    /// Whether a withheld capability exports a type of the given simple name -
    /// either from an assembly exclusive to it, or from one of its dedicated
    /// namespaces inside the shared contracts assembly.
    /// </summary>
    private static bool ExportsType(ICapability capability, string name)
    {
        var shared = typeof(ILambdaResources).Assembly;
        var rootNamespace = typeof(ILambdaResources).Namespace ?? string.Empty;
        var dedicatedNamespaces = capability.Compilation.Namespaces.Where(n => n != rootNamespace).ToHashSet(StringComparer.Ordinal);

        var assemblies = capability.Compilation.Assemblies
                                   .Concat(capability.Compilation.Binding is { } binding ? [binding.ContractType.Assembly] : [])
                                   .Distinct();

        foreach (var assembly in assemblies)
        {
            var types = Exported.GetOrAdd(assembly.FullName ?? assembly.GetName().Name ?? string.Empty, _ => Read(assembly));

            if (assembly == shared)
            {
                if (dedicatedNamespaces.Count > 0 && types.Any(t => dedicatedNamespaces.Contains(t.Namespace) && t.Name == name))
                {
                    return true;
                }
            }
            else if (types.Any(t => t.Name == name))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// What a lambda is told about a name of a capability it may not use.
    /// </summary>
    internal static string Describe(string name, ICapability capability)
    {
        var hint = capability.Info.RequestHint is { Length: > 0 } said ? $" Asking, say {Lowered(said)}" : string.Empty;

        return $"'{name}' belongs to the capability '{capability.Id}' ({capability.Info.Name}: {Lowered(capability.Info.Summary)}), which this lambda may not use. "
             + $"Its tier does not allow it, or the operator of the installation declined it. Where the tier lets its owner ask, the operator decides on a request "
             + $"(request_capability '{capability.Id}'; read_capability says what it offers).{hint}"
             + " Without it, write the lambda so that it does not need it.";
    }

    #endregion

    #region Helpers

    /// <summary>
    /// The name a diagnostic is about: as written where it stands, and in full
    /// where it is part of a qualified name or a using directive.
    /// </summary>
    private static (string Simple, string Full)? Named(Diagnostic diagnostic)
    {
        if (diagnostic.Location.SourceTree is not { } tree || !diagnostic.Location.IsInSource)
        {
            return null;
        }

        var node = tree.GetRoot().FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true);

        if (node is not SimpleNameSyntax simple)
        {
            return null;
        }

        // the outermost name this one is part of - Microsoft.Data.Sqlite, not Data
        SyntaxNode outer = simple;

        while (outer.Parent is QualifiedNameSyntax or AliasQualifiedNameSyntax)
        {
            outer = outer.Parent;
        }

        return (simple.Identifier.ValueText, outer.ToString());
    }

    private static bool Within(string name, string space)
        => name == space || name.StartsWith(space + ".", StringComparison.Ordinal) || space.StartsWith(name + ".", StringComparison.Ordinal);

    private static IReadOnlyList<(string Namespace, string Name)> Read(Assembly assembly)
    {
        try
        {
            return [.. assembly.GetExportedTypes()
                               .Where(t => !t.IsNested && t.Namespace != null)
                               .Select(t => (t.Namespace!, t.Name.Split('`')[0]))];
        }
        catch (Exception e) when (e is NotSupportedException or ReflectionTypeLoadException or FileNotFoundException)
        {
            return [];
        }
    }

    private static string Lowered(string text)
    {
        var trimmed = text.Trim().TrimEnd('.');
        return trimmed.Length > 1 && char.IsUpper(trimmed[0]) && !char.IsUpper(trimmed[1]) ? char.ToLowerInvariant(trimmed[0]) + trimmed[1..] : trimmed;
    }

    #endregion

}
