using Microsoft.CodeAnalysis;

namespace GenHTTP.Lambda.Services.Deployment.Compilation;

internal static partial class HostGuard
{

    #region Policy

    /// <summary>
    /// The types the other passes of the guard look up by their names.
    /// </summary>
    private static readonly string[] LookedUp =
    [
        "System.Data.Common.DbConnection", "System.Threading.Tasks.Task", "System.Threading.Tasks.ValueTask",
        "System.Threading.SemaphoreSlim", "System.IAsyncDisposable"
    ];

    /// <summary>
    /// Every entry of the guard's lists that resolves to nothing in the
    /// references of this compilation, saying what it is.
    /// </summary>
    /// <remarks>
    /// The lists name namespaces, types and members by their metadata names,
    /// and a name that resolves to nothing refuses nothing: a type renamed
    /// or moved by a new release of what lambdas compile against, an entry
    /// misspelled, would leave open what it was written to close, and nobody
    /// would notice. So every entry must resolve to something lambdas are
    /// compiled against, and one that no longer does is found by a test
    /// rather than by somebody going around it.
    /// </remarks>
    internal static IReadOnlyList<string> Unresolved(Microsoft.CodeAnalysis.Compilation compilation)
    {
        var unresolved = new List<string>();

        foreach (var space in Namespaces.Select(n => n.Namespace).Concat(Exceptions).Concat(AnywhereNamespaces))
        {
            if (!HasNamespace(compilation, space))
            {
                unresolved.Add($"namespace {space}");
            }
        }

        foreach (var type in Anywhere.Keys.Concat(Types.Keys).Concat(LookedUp))
        {
            if (TypesOf(compilation, type).Count == 0)
            {
                unresolved.Add($"type {type}");
            }
        }

        foreach (var rule in Members.SelectMany(g => g))
        {
            if (!HasMember(compilation, rule.Type, rule.Name))
            {
                unresolved.Add($"member {rule.Type}.{rule.Name}");
            }
        }

        foreach (var (type, members) in Assessed)
        {
            foreach (var member in members.Where(m => !HasMember(compilation, type, m)))
            {
                unresolved.Add($"member {type}.{member}");
            }
        }

        foreach (var type in Keeping.Concat(Tainted.Keys).Where(k => TypesOf(compilation, k).Count == 0))
        {
            unresolved.Add($"type {type}");
        }

        foreach (var member in TypeMembers)
        {
            if (!HasMember(compilation, "System.Type", member))
            {
                unresolved.Add($"member System.Type.{member}");
            }
        }

        foreach (var (space, type) in AvailableEntries())
        {
            if (type == null ? !HasNamespace(compilation, space) : TypesOf(compilation, $"{space}.{type}").Count == 0)
            {
                unresolved.Add(type == null ? $"namespace {space}" : $"type {space}.{type}");
            }
        }

        foreach (var (space, type) in Unassessed(compilation))
        {
            unresolved.Add($"type {space}.{type}, neither listed nor refused");
        }

        foreach (var (type, members) in Leading)
        {
            if (TypesOf(compilation, type).Count == 0)
            {
                unresolved.Add($"type {type}");
                continue;
            }

            foreach (var member in members ?? [])
            {
                if (!HasMember(compilation, type, member))
                {
                    unresolved.Add($"member {type}.{member}");
                }
            }
        }

        return unresolved;
    }

    /// <summary>
    /// The public types of the namespaces listed type by type that neither
    /// list names: added by a new release of .NET, and not assessed yet.
    /// </summary>
    /// <remarks>
    /// What connects is connectivity's, decided by its surface
    /// (<see cref="SurfaceGuard"/>), and not this list's to name.
    /// </remarks>
    private static IEnumerable<(string Namespace, string Type)> Unassessed(Microsoft.CodeAnalysis.Compilation compilation)
    {
        var network = ReferenceProvider.NetworkAssemblies().ToHashSet(StringComparer.Ordinal);

        foreach (var (space, listed) in Listed)
        {
            Unlisted.TryGetValue(space, out var refused);

            foreach (var found in FindNamespace(compilation, space)?.GetTypeMembers() ?? [])
            {
                if (found.DeclaredAccessibility == Accessibility.Public && !network.Contains(found.ContainingAssembly.Name)
                    && !listed.Contains(found.MetadataName) && refused?.Contains(found.MetadataName) != true)
                {
                    yield return (space, found.MetadataName);
                }
            }
        }
    }

    private static bool HasNamespace(Microsoft.CodeAnalysis.Compilation compilation, string name) => FindNamespace(compilation, name) != null;

    private static INamespaceSymbol? FindNamespace(Microsoft.CodeAnalysis.Compilation compilation, string name)
    {
        INamespaceSymbol? space = compilation.GlobalNamespace;

        foreach (var part in name.Split('.'))
        {
            space = space?.GetNamespaceMembers().FirstOrDefault(n => n.Name == part);
        }

        return space;
    }

    private static IReadOnlyList<INamedTypeSymbol> TypesOf(Microsoft.CodeAnalysis.Compilation compilation, string name)
        => compilation.GetTypesByMetadataName(name);

    /// <summary>
    /// Whether the type, or what it derives from or implements, has a member
    /// of this name - a property of <see cref="Type"/> may be declared by
    /// <see cref="System.Reflection.MemberInfo"/>.
    /// </summary>
    private static bool HasMember(Microsoft.CodeAnalysis.Compilation compilation, string type, string member)
    {
        foreach (var found in TypesOf(compilation, type))
        {
            for (INamedTypeSymbol? current = found; current != null; current = current.BaseType)
            {
                if (current.GetMembers(member).Length > 0)
                {
                    return true;
                }
            }

            if (found.AllInterfaces.Any(i => i.GetMembers(member).Length > 0))
            {
                return true;
            }
        }

        return false;
    }

    #endregion

}
