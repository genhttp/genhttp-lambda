using System.Runtime.CompilerServices;

using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Capabilities;
using GenHTTP.Lambda.Services.Capabilities;

using GenHTTP.Lambda.Services.Deployment.Model;

using Microsoft.CodeAnalysis;

namespace GenHTTP.Lambda.Services.Deployment.Compilation;

/// <summary>
/// Judges what the code of a lambda reaches by the surfaces of the
/// capabilities: what one it may not use claims is refused for want of it,
/// what one it may use does not offer is refused as such.
/// </summary>
/// <remarks>
/// <para>
/// Asked after the platform's own policy (<see cref="HostGuard"/>), which
/// refuses inside a surface what it refuses anywhere: a surface only
/// narrows. What it refuses is refused as the capability's - for want of
/// connectivity (LAMBDA0003) or of another capability (LAMBDA0004) - never as
/// what no lambda may do, since an owner may ask for it.
/// </para>
/// <para>
/// Decided on what the code resolves to, by <see cref="SymbolKey"/>: a type
/// by its full name and assembly, a member overload by overload. A
/// namespace is that namespace, not those below it; a type stands for its
/// nested types. The contract a capability binds is part of it, so a
/// lambda that may not use it does not name it either.
/// </para>
/// </remarks>
internal sealed class SurfaceGuard
{
    private static readonly ConditionalWeakTable<ICapability, Keys> Known = [];

    /// <summary>
    /// The assembly of the contracts every lambda is compiled with, which no
    /// capability owns.
    /// </summary>
    private static readonly string Contracts = typeof(ILambdaResources).Assembly.GetName().Name!;

    private readonly IReadOnlyList<(ICapability Capability, Keys Keys)> _granted;

    private readonly IReadOnlyList<(ICapability Capability, Keys Keys)> _withheld;

    #region Initialization

    private SurfaceGuard(IReadOnlyList<(ICapability, Keys)> granted, IReadOnlyList<(ICapability, Keys)> withheld)
    {
        _granted = granted;
        _withheld = withheld;
    }

    internal static SurfaceGuard Of(CapabilityGate gate)
        => new([.. gate.Granted.Select(c => (c, KeysOf(c)))], [.. gate.Withheld.Select(c => (c, KeysOf(c)))]);

    #endregion

    #region Functionality

    /// <summary>
    /// Why the code may not reach a type or member through the capabilities,
    /// said whole, or nothing where it may.
    /// </summary>
    internal (string Id, string Message)? Judge(ISymbol symbol)
    {
        if (symbol is ITypeSymbol type)
        {
            return Type(type, symbol);
        }

        if (SymbolKey.Of(symbol) is { } key)
        {
            foreach (var (capability, keys) in _withheld)
            {
                if (keys.ClaimedMembers.Contains(key))
                {
                    return Wanting(capability, symbol, fetches: true);
                }
            }

            foreach (var (capability, keys) in _granted)
            {
                if (keys.Refused.Contains(key))
                {
                    return (WithheldDiagnostics.Id, $"'{HostGuard.Display(symbol)}' is not available to a lambda, even one that may use the capability '{capability.Id}' ({capability.Info.Name}).");
                }
            }
        }

        return symbol.ContainingType is { } owner ? Type(owner, symbol) : null;
    }

    /// <summary>
    /// The capability the lambda may not use that a type or member is, said
    /// whole, or nothing: asked of what the platform refuses as well.
    /// </summary>
    internal (string Id, string Message)? Wanting(ISymbol symbol)
    {
        if (_withheld.Count == 0)
        {
            return null;
        }

        if (SymbolKey.Of(symbol) is { } key && _withheld.FirstOrDefault(w => w.Keys.ClaimedMembers.Contains(key)) is { Capability: { } fetching })
        {
            return Wanting(fetching, symbol, fetches: true);
        }

        var type = symbol as INamedTypeSymbol ?? symbol.ContainingType;

        return type != null && Claimed(type) is { } claiming ? Wanting(claiming, symbol, fetches: false) : null;
    }

    /// <summary>
    /// Refuses importing a namespace a capability the lambda may not use
    /// claims, by the namespace the directive resolves to.
    /// </summary>
    /// <remarks>
    /// Whatever the code then names of it is refused as it is reached; the
    /// import says, before anything is named, what it would need.
    /// </remarks>
    internal IReadOnlyList<CompilationDiagnostic> InspectImports(Microsoft.CodeAnalysis.Compilation compilation)
    {
        if (!_withheld.Any(w => w.Keys.ClaimedNamespaces.Count > 0))
        {
            return [];
        }

        var findings = new List<CompilationDiagnostic>();

        foreach (var tree in compilation.SyntaxTrees)
        {
            SemanticModel? model = null;

            foreach (var directive in tree.GetRoot().DescendantNodes(n => n is not Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax
                                                                                 or Microsoft.CodeAnalysis.CSharp.Syntax.BaseNamespaceDeclarationSyntax)
                                                .OfType<Microsoft.CodeAnalysis.CSharp.Syntax.UsingDirectiveSyntax>())
            {
                if (directive.Name is not { } name || !CodeReach.IsWritten(name.GetLocation()))
                {
                    continue;
                }

                if ((model ??= compilation.GetSemanticModel(tree)).GetSymbolInfo(name).Symbol is not INamespaceSymbol space)
                {
                    continue;
                }

                var full = space.ToDisplayString();

                if (_withheld.FirstOrDefault(w => w.Keys.ClaimedNamespaces.Contains(full)) is not { Capability: { } claiming })
                {
                    continue;
                }

                var (id, message) = Wanting(claiming, space, fetches: false);

                var span = name.GetLocation().GetMappedLineSpan();

                findings.Add(new CompilationDiagnostic("Error", id, message, span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1,
                                                       span.HasMappedPath ? span.Path : null));
            }
        }

        return findings;
    }

    private (string Id, string Message)? Type(ITypeSymbol type, ISymbol shown)
    {
        switch (type)
        {
            case IArrayTypeSymbol array:
                return Type(array.ElementType, array.ElementType);

            case IPointerTypeSymbol pointer:
                return Type(pointer.PointedAtType, pointer.PointedAtType);

            case INamedTypeSymbol named when named.TypeKind != TypeKind.Error:
                if (Claimed(named) is { } claiming)
                {
                    return Wanting(claiming, shown, fetches: false);
                }

                if (Unoffered(named) is { } owning)
                {
                    return (WithheldDiagnostics.Id, $"'{HostGuard.Display(shown)}' is not among what the capability '{owning.Id}' ({owning.Info.Name}) offers a lambda"
                                                    + (owning.Compilation.Binding is { } binding ? $": reach it through {binding.MemberName}." : "."));
                }

                foreach (var argument in named.TypeArguments)
                {
                    if (Type(argument, argument) is { } refused)
                    {
                        return refused;
                    }
                }

                return null;

            default:
                return null;
        }
    }

    /// <summary>
    /// Whether a capability decides about a type or member rather than the
    /// platform's list of what is available: it is in the own assembly of a
    /// capability the lambda may use, or a capability claims it.
    /// </summary>
    /// <remarks>
    /// A capability assessed what it claims - the mail client, the
    /// resolvers of XML - so the platform's list need not name it; what it
    /// is in either case is judged by <see cref="Judge"/>.
    /// </remarks>
    internal bool Decides(ISymbol symbol)
    {
        var type = symbol as INamedTypeSymbol ?? symbol.ContainingType;

        if (type == null)
        {
            return false;
        }

        var assembly = type.ContainingAssembly?.Identity.Name;

        var space = NamespaceOf(type);

        var key = symbol is INamedTypeSymbol ? null : SymbolKey.Of(symbol);

        foreach (var (_, keys) in _granted.Concat(_withheld))
        {
            if (assembly != null && keys.Own.Contains(assembly) || keys.ClaimedNamespaces.Contains(space) || key != null && keys.ClaimedMembers.Contains(key))
            {
                return true;
            }

            for (var current = type; current != null; current = current.ContainingType)
            {
                if (keys.ClaimedTypes.Contains(SymbolKey.Of(current)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// The capability the lambda may not use that claims a type, or nothing.
    /// </summary>
    private ICapability? Claimed(INamedTypeSymbol type)
    {
        if (_withheld.Count == 0)
        {
            return null;
        }

        var space = NamespaceOf(type);

        foreach (var (capability, keys) in _withheld)
        {
            if (keys.ClaimedNamespaces.Contains(space))
            {
                return capability;
            }

            for (var current = type; current != null; current = current.ContainingType)
            {
                if (keys.ClaimedTypes.Contains(SymbolKey.Of(current)))
                {
                    return capability;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The capability whose own assembly a type is in and whose surface does
    /// not offer it, or nothing.
    /// </summary>
    /// <remarks>
    /// Where two capabilities the lambda may use share an assembly, what
    /// either offers is offered.
    /// </remarks>
    private ICapability? Unoffered(INamedTypeSymbol type)
    {
        if (type.ContainingAssembly is not { } assembly)
        {
            return null;
        }

        var name = assembly.Identity.Name;

        ICapability? owning = null;

        foreach (var (capability, keys) in _granted)
        {
            if (!keys.Own.Contains(name))
            {
                continue;
            }

            if (keys.Offers(type, name, NamespaceOf(type)))
            {
                return null;
            }

            owning ??= capability;
        }

        return owning;
    }

    private static (string Id, string Message) Wanting(ICapability capability, ISymbol what, bool fetches)
    {
        var shown = HostGuard.Display(what);

        if (capability.Id == CapabilityIds.Connectivity)
        {
            var does = fetches ? "fetches from the address it is given, which may be another server's" : "connects to other servers";

            return (ConnectivityGuard.Id, $"'{shown}' {does}, {ConnectivityGuard.Message}");
        }

        return (WithheldDiagnostics.Id, WithheldDiagnostics.Describe(shown, capability));
    }

    #endregion

    #region Resolution

    /// <summary>
    /// Every entry of the surfaces of these capabilities that resolves to
    /// nothing in what a lambda granted them is compiled against - or to
    /// something else: a type of that name in another assembly.
    /// </summary>
    /// <remarks>
    /// The platform checks a surface by reflection as it starts; this asks
    /// the compiler, which is what the guard decides on.
    /// </remarks>
    internal static IReadOnlyList<string> Unresolved(IReadOnlyList<ICapability> capabilities)
    {
        var references = ReferenceProvider.Resolve().ToList();

        foreach (var assembly in capabilities.SelectMany(c => c.Compilation.Assemblies.Concat(c.Compilation.Binding is { } b ? [b.ContractType.Assembly] : [])).Distinct())
        {
            if (!assembly.IsDynamic && !string.IsNullOrEmpty(assembly.Location))
            {
                references.Add(MetadataReference.CreateFromFile(assembly.Location));
            }
        }

        var compilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create("surfaces", references: references);

        var unresolved = new List<string>();

        foreach (var capability in capabilities)
        {
            var surface = capability.Compilation.Surface;

            foreach (var assembly in surface.Assemblies)
            {
                if (!compilation.ReferencedAssemblyNames.Any(n => n.Name == assembly.GetName().Name))
                {
                    unresolved.Add($"{capability.Id}: assembly {assembly.GetName().Name}");
                }
            }

            foreach (var space in surface.Namespaces.Concat(surface.Claims.Namespaces))
            {
                if (FindNamespace(compilation, space) is not { } found || !found.GetTypeMembers().Any(t => t.DeclaredAccessibility == Accessibility.Public))
                {
                    unresolved.Add($"{capability.Id}: namespace {space}");
                }
            }

            foreach (var type in surface.Types.Concat(surface.Claims.Types))
            {
                if (Resolve(compilation, type) == null)
                {
                    unresolved.Add($"{capability.Id}: type {SymbolKey.Of(type)}");
                }
            }

            foreach (var member in surface.Claims.Members.Concat(surface.Refused))
            {
                var key = SymbolKey.Of(member);

                if (member.DeclaringType is not { } declaring || Resolve(compilation, declaring) is not { } owner
                    || !owner.GetMembers(member is System.Reflection.ConstructorInfo ? ".ctor" : member.Name).Any(m => SymbolKey.Of(m) == key))
                {
                    unresolved.Add($"{capability.Id}: member {key}");
                }
            }
        }

        return unresolved;
    }

    private static INamedTypeSymbol? Resolve(Microsoft.CodeAnalysis.Compilation compilation, Type type)
    {
        var definition = type.IsGenericType ? type.GetGenericTypeDefinition() : type;

        return compilation.GetTypesByMetadataName(definition.FullName ?? string.Empty)
                          .FirstOrDefault(t => t.ContainingAssembly.Identity.Name == definition.Assembly.GetName().Name);
    }

    private static INamespaceSymbol? FindNamespace(Microsoft.CodeAnalysis.Compilation compilation, string name)
    {
        INamespaceSymbol? space = compilation.GlobalNamespace;

        foreach (var part in name.Split('.'))
        {
            space = space?.GetNamespaceMembers().FirstOrDefault(n => n.Name == part);
        }

        return space;
    }

    #endregion

    #region Keys

    private static Keys KeysOf(ICapability capability) => Known.GetValue(capability, Keys.Of);

    private static string NamespaceOf(INamedTypeSymbol type)
    {
        var outermost = type;

        while (outermost.ContainingType != null)
        {
            outermost = outermost.ContainingType;
        }

        return outermost.ContainingNamespace is { IsGlobalNamespace: false } space ? space.ToDisplayString() : string.Empty;
    }

    /// <summary>
    /// A surface as the guard asks it: by the names of assemblies and
    /// namespaces, and by <see cref="SymbolKey"/>.
    /// </summary>
    /// <param name="Own">The simple names of the capability's own assemblies, which no lambda that may not use it is handed</param>
    private sealed record Keys(IReadOnlySet<string> Own, IReadOnlySet<string> Assemblies, IReadOnlySet<string> Namespaces, IReadOnlySet<string> Types,
                              IReadOnlySet<string> ClaimedNamespaces, IReadOnlySet<string> ClaimedTypes, IReadOnlySet<string> ClaimedMembers,
                              IReadOnlySet<string> Refused)
    {

        internal static Keys Of(ICapability capability)
        {
            var compilation = capability.Compilation;
            var surface = compilation.Surface;

            var own = new HashSet<string>(compilation.Assemblies.Select(a => a.GetName().Name).OfType<string>(), StringComparer.Ordinal);

            var types = new HashSet<string>(surface.Types.Select(SymbolKey.Of), StringComparer.Ordinal);
            var claimed = new HashSet<string>(surface.Claims.Types.Select(SymbolKey.Of), StringComparer.Ordinal);

            if (compilation.Binding is { } binding)
            {
                var contract = SymbolKey.Of(binding.ContractType);

                // the contract is the capability's: offered where its assembly
                // is the capability's own, claimed where every lambda has it
                if (binding.ContractType.Assembly.GetName().Name is { } name && name != Contracts && !binding.ContractType.Assembly.IsDynamic)
                {
                    own.Add(name);
                    types.Add(contract);
                }
                else
                {
                    claimed.Add(contract);
                }
            }

            own.Remove(Contracts);

            return new Keys(own,
                            new HashSet<string>(surface.Assemblies.Select(a => a.GetName().Name).OfType<string>(), StringComparer.Ordinal),
                            new HashSet<string>(surface.Namespaces, StringComparer.Ordinal),
                            types,
                            new HashSet<string>(surface.Claims.Namespaces, StringComparer.Ordinal),
                            claimed,
                            new HashSet<string>(surface.Claims.Members.Select(SymbolKey.Of), StringComparer.Ordinal),
                            new HashSet<string>(surface.Refused.Select(SymbolKey.Of), StringComparer.Ordinal));
        }

        internal bool Offers(INamedTypeSymbol type, string assembly, string space)
        {
            if (Assemblies.Contains(assembly) || Namespaces.Contains(space))
            {
                return true;
            }

            for (var current = type; current != null; current = current.ContainingType)
            {
                if (Types.Contains(SymbolKey.Of(current)))
                {
                    return true;
                }
            }

            return false;
        }

    }

    #endregion

}
