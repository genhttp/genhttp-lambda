using System.Reflection;
using System.Runtime.CompilerServices;

using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Capabilities;
using GenHTTP.Lambda.Services.Databases;
using GenHTTP.Lambda.Services.Deployment.Compilation;
using GenHTTP.Lambda.Services.Deployment.Model;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// Whether code uses a capability: by its member, a type of its own, a
/// namespace of its, or - for connecting - what the code guard finds
/// connecting.
/// </summary>
/// <remarks>
/// A guess good enough to tell an owner and an agent which capabilities the
/// code needs, and to leave out of a project what it does not - the compiler
/// is what decides. Asked by the export and by what a lambda's capabilities
/// are said to be alike, so the two cannot differ; read once a version (see
/// VersionFactsCache), and for a feature, whose code changes, when asked.
///
/// Names are read as the compiler reads them (<see cref="CodeNames"/>), so a
/// comment or a string naming a capability is not a use of it, and a type of
/// a namespace every file imports is, though the code never writes the
/// namespace.
/// </remarks>
internal static class CapabilityUse
{

    /// <summary>
    /// The names of the types each assembly a capability brings declares in
    /// its namespaces - read once an assembly, and let go of with it.
    /// </summary>
    private static readonly ConditionalWeakTable<Assembly, IReadOnlyList<(string Namespace, string Name)>> Declared = new();

    /// <summary>
    /// The ids of the given capabilities that code uses.
    /// </summary>
    /// <param name="compiled">The files of the code that are compiled</param>
    /// <param name="connects">Whether it connects to other servers, where that was read already - it takes parsing</param>
    public static IReadOnlySet<string> UsedBy(IEnumerable<ICapability> capabilities, IReadOnlyList<LambdaFile> compiled, bool? connects = null)
    {
        var names = CodeNames.Of([.. compiled.Where(f => f.IsCompiled).Select(f => f.Code)]);

        var used = new HashSet<string>(StringComparer.Ordinal);

        foreach (var capability in capabilities)
        {
            var uses = capability.Id == CapabilityIds.Connectivity
                ? connects ??= CodeGuard.Connects(compiled)
                : Names(capability.Id, capability.Compilation.Binding?.MemberName, capability.Compilation.Namespaces, TypesOf(capability), names);

            if (uses)
            {
                used.Add(capability.Id);
            }
        }

        return used;
    }

    /// <summary>
    /// Whether the code names a capability: by its member, a type of its own
    /// or a namespace of its.
    /// </summary>
    /// <param name="types">The types it brings that code may name without their namespace</param>
    public static bool Names(string capability, string? member, IReadOnlyList<string> namespaces, IReadOnlySet<string> types, CodeNames code)
    {
        // the database as before: by what connects to it, or SQLite named
        if (capability == CapabilityIds.Database)
        {
            return DatabaseService.Uses(code.Text) || code.Text.Contains("Sqlite", StringComparison.Ordinal);
        }

        return (member != null && code.Names(member))
            || types.Any(code.Names)
            || namespaces.Any(code.NamesWithin);
    }

    /// <summary>
    /// The types a capability brings that code may name without writing
    /// their namespace: those of the assemblies only it brings, in the
    /// namespaces every file imports for it.
    /// </summary>
    /// <remarks>
    /// Never those of the contracts every lambda compiles against, where the
    /// platform's own declare theirs: naming one of those is not a use of
    /// any capability in particular.
    /// </remarks>
    public static IReadOnlySet<string> TypesOf(ICapability capability)
    {
        var compilation = capability.Compilation;

        if (compilation.Namespaces.Count == 0)
        {
            return new HashSet<string>();
        }

        var rootNamespace = typeof(ILambdaResources).Namespace ?? string.Empty;
        var imported = compilation.Namespaces.Where(n => n != rootNamespace).ToHashSet(StringComparer.Ordinal);

        if (imported.Count == 0)
        {
            return new HashSet<string>();
        }

        var assemblies = compilation.Assemblies.Concat(compilation.Binding is { } binding ? [binding.ContractType.Assembly] : [])
                                    .Distinct();

        return assemblies.SelectMany(a => Declared.GetValue(a, Read))
                         .Where(t => imported.Contains(t.Namespace))
                         .Select(t => t.Name)
                         .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// The public types an assembly declares, by namespace and name as code
    /// writes it - without the arity of a generic one.
    /// </summary>
    /// <remarks>
    /// One whose types cannot all be loaded gives those it can: what is not
    /// there is not named by code that compiles either.
    /// </remarks>
    private static IReadOnlyList<(string Namespace, string Name)> Read(Assembly assembly)
    {
        Type[] types;

        try
        {
            types = assembly.GetExportedTypes();
        }
        catch (ReflectionTypeLoadException e)
        {
            types = [.. e.Types.OfType<Type>().Where(t => t.IsPublic)];
        }
        catch (NotSupportedException)
        {
            // made at runtime, with nothing to read: named by its namespace
            types = [];
        }

        return [.. types.Where(t => !t.IsNested && t.Namespace != null)
                        .Select(t => (t.Namespace!, t.Name.Contains('`') ? t.Name[..t.Name.IndexOf('`')] : t.Name))];
    }

}
