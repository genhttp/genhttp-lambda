using System.Collections.Concurrent;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;

using GenHTTP.Lambda.Api.Databases;

using Microsoft.CodeAnalysis;

namespace GenHTTP.Lambda.Services.Deployment.Compilation;

/// <summary>
/// Decides which assemblies a lambda is compiled against: .NET, what it
/// builds handlers and keeps records with, the assemblies these need - and
/// nothing else the process has, so a snippet cannot even name those types,
/// let alone call them.
/// </summary>
/// <remarks>
/// A list of what is handed, not of what is kept back. The process holds
/// whatever its host put into it - the compiler, the engine, this
/// application, the client library of a system a host reaches for an
/// integration or for a capability, a capability that another platform of
/// the process installs or that the host no longer does - and a list of
/// what to keep back would hand every one of those nobody thought of. A
/// capability's own assemblies are handed only where the lambda may use it
/// (<see cref="CapabilityGate"/>).
///
/// .NET is handed whole, but for what connects to other servers where the
/// lambda may not (<see cref="Network"/>): it is what code is written in.
/// The shared framework of ASP.NET Core is not .NET's but the host's, which
/// it has where it serves on Kestrel: only what something handed needs of it
/// is handed.
///
/// Entity Framework Core and Evolve are in: a lambda keeps its records with
/// the first if it likes, and migrates the schema with the second, on the
/// connection it is handed. The client library of a database is in only where
/// the database integration names it (<see cref="DatabaseBinding.Assemblies"/>):
/// one a lambda could name would let it open connections of its own, to any
/// file or server. What is under them - the native SQLite and its bindings,
/// and the dependency injection Entity Framework builds its services with -
/// stays out, so the handle of a connection and the services behind a context
/// are types the code cannot name. The code guard keeps a context on the
/// connection the lambda is handed, see <see cref="DatabaseGuard.InspectEntityFramework" />.
/// </remarks>
public static class ReferenceProvider
{

    /// <summary>
    /// What a lambda is compiled against of the platform's own: the contracts
    /// its workspace, resources, secrets and database are typed by - and
    /// nothing else of an assembly of GenHTTP Lambda.
    /// </summary>
    internal const string Contracts = "GenHTTP.Lambda.Capabilities";

    /// <summary>
    /// What a lambda is handed besides .NET, by the names of the assemblies:
    /// the API and the modules of GenHTTP it builds its handlers with, the
    /// contracts of the platform, Entity Framework Core and Evolve - with what
    /// they need in turn.
    /// </summary>
    private static readonly string[] Roots =
    [
        "GenHTTP.Api",
        Contracts,
        "Microsoft.EntityFrameworkCore",
        "Microsoft.EntityFrameworkCore.Relational",
        "Evolve",
        .. ModuleCatalog.Modules.Select(m => $"GenHTTP.Modules.{m}")
    ];

    /// <summary>
    /// What is never handed, though something handed needs it, by the names
    /// of the assemblies they start with - nor what only these need.
    /// </summary>
    private static readonly string[] Excluded =
    [
        "GenHTTP.Lambda",
        "GenHTTP.Engine",
        "GenHTTP.Testing",
        "GenHTTP.Modules.DependencyInjection",
        "GenHTTP.Modules.ReverseProxy",
        "Microsoft.CodeAnalysis",
        "Microsoft.Extensions.DependencyInjection",
        "Newtonsoft.Json",
        "protobuf-net",
        "SQLitePCLRaw",
        "YamlDotNet",
        "ioxide"
    ];

    /// <summary>
    /// The client libraries of databases the platform knows of, by the names
    /// of their assemblies: handed to a lambda only where the integration of
    /// its database names them.
    /// </summary>
    private static readonly string[] DatabaseClients =
    [
        "Microsoft.Data.Sqlite",
        "Microsoft.EntityFrameworkCore.Sqlite",
        "Npgsql",
        "MySqlConnector",
        "MySql.",
        "Pomelo.",
        "Microsoft.Data.SqlClient",
        "Microsoft.EntityFrameworkCore.SqlServer",
        "Oracle."
    ];

    /// <summary>
    /// What a lambda that may not connect to other servers is compiled
    /// without, by the names of the assemblies they start with.
    /// </summary>
    private static readonly string[] Network =
    [
        "System.Net.Http",
        "System.Net.Sockets",
        "System.Net.Requests",
        "System.Net.WebClient",
        "System.Net.WebSockets.Client",
        "System.Net.Quic",
        "System.Net.NameResolution",
        "System.Net.Ping",
        "System.Net.NetworkInformation",
        "System.IO.Pipes"
    ];

    /// <summary>
    /// The name of the runtime pack a self-contained application carries .NET
    /// in, as its deps file names it - followed by the runtime it is for.
    /// </summary>
    private const string RuntimePack = "runtimepack.Microsoft.NETCore.App.Runtime.";

    private static readonly Lazy<TrustedAssemblies> Trusted = new(ReadTrusted, LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly ConcurrentDictionary<string, MetadataReference> Read = new(StringComparer.Ordinal);

    private static readonly ConcurrentDictionary<string, MetadataReference[]> Allowed = new(StringComparer.Ordinal);

    private static readonly ConcurrentDictionary<(string Clients, string Gate), MetadataReference[]> Filtered = [];

    #region Functionality

    /// <summary>
    /// Every metadata reference that may be handed to a lambda, whatever
    /// keeps its database - for what asks which namespaces there are.
    /// </summary>
    public static MetadataReference[] Resolve() => AllowedFor(DatabaseClients);

    /// <summary>
    /// The metadata references a lambda is compiled against: .NET and what it
    /// builds with, with the client library of a database its integration
    /// names, the assemblies of what it may not use taken away, and those of
    /// what it may use handed to it.
    /// </summary>
    /// <remarks>
    /// The same references whatever is asked, filtered once per combination -
    /// nothing is read twice. What connects to other servers is the
    /// capability connectivity's, taken away as any other's; it is left out
    /// by its names as well, so a lambda that may not connect is not handed
    /// it where the capability could not name an assembly of the process.
    /// </remarks>
    /// <param name="binding">How the lambda is bound to its database</param>
    /// <param name="gate">What it is compiled with of the capabilities</param>
    internal static MetadataReference[] Resolve(DatabaseBinding binding, CapabilityGate gate)
        => Filtered.GetOrAdd((string.Join(',', binding.Assemblies), $"{gate.Connects}|{gate.References}"), _ => Filter(binding, gate));

    /// <summary>
    /// The assemblies of the framework that connect to other servers, as far
    /// as the process has them: what a lambda is handed once it may connect.
    /// </summary>
    internal static IReadOnlyList<string> NetworkAssemblies()
        => [.. Trusted.Value.Framework.Where(n => Starts(n, Network)).Order(StringComparer.Ordinal)];

    /// <summary>
    /// What would be handed to a lambda bound to its database this way among
    /// these assemblies, by their names - the rule itself, for the process or
    /// for the assemblies another application would run with.
    /// </summary>
    /// <param name="assemblies">The assemblies there are, by their names</param>
    /// <param name="framework">The names of those that are .NET's</param>
    /// <param name="clients">The client libraries of a database the lambda is handed, by the beginning of their names</param>
    /// <param name="references">The names of the assemblies an assembly references, by where it is</param>
    internal static IReadOnlyList<string> Allow(IReadOnlyDictionary<string, string> assemblies, IReadOnlySet<string> framework, IReadOnlyList<string> clients,
                                                Func<string, IEnumerable<string>> references)
    {
        var handed = framework.Where(n => assemblies.ContainsKey(n) && !IsExcluded(n)).ToList();

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var waiting = new Queue<string>([.. Roots, .. assemblies.Keys.Where(n => Starts(n, clients))]);

        while (waiting.TryDequeue(out var name))
        {
            if (!seen.Add(name) || framework.Contains(name) || IsExcluded(name) || (Starts(name, DatabaseClients) && !Starts(name, clients))
             || !assemblies.TryGetValue(name, out var path))
            {
                continue;
            }

            handed.Add(name);

            foreach (var reference in references(path))
            {
                waiting.Enqueue(reference);
            }
        }

        return handed;
    }

    #endregion

    #region Filtering

    private static MetadataReference[] AllowedFor(IReadOnlyList<string> clients)
        => Allowed.GetOrAdd(string.Join(',', clients), _ =>
        {
            var trusted = Trusted.Value;

            var references = new List<MetadataReference>();

            foreach (var name in Allow(trusted.Assemblies, trusted.Framework, clients, ReferencesOf))
            {
                try
                {
                    references.Add(ReferenceOf(trusted.Assemblies[name]));
                }
                catch (Exception)
                {
                    // an assembly that cannot be read simply is not available to lambdas
                }
            }

            return [.. references];
        });

    private static MetadataReference[] Filter(DatabaseBinding binding, CapabilityGate gate)
    {
        var kept = AllowedFor(binding.Assemblies).Where(r => (gate.Connects || !IsNetwork(r)) && !gate.Taken.Contains(NameOf(r))).ToList();

        var known = kept.Select(NameOf).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // what the lambda may use besides, read as the rest are, the
        // metadata alone - not what that needs: a capability names what
        // lambdas compile against of it, and a client library of a system
        // behind it is no lambda's to name
        foreach (var location in gate.Handed.Where(l => !known.Contains(Path.GetFileNameWithoutExtension(l)) && File.Exists(l)))
        {
            kept.Add(ReferenceOf(location));
        }

        return [.. kept];
    }

    private static string NameOf(MetadataReference reference)
        => reference is PortableExecutableReference { FilePath: { } path } ? Path.GetFileNameWithoutExtension(path) : string.Empty;

    private static bool IsExcluded(string name) => name != Contracts && Starts(name, Excluded);

    private static bool IsNetwork(MetadataReference reference)
        => reference is PortableExecutableReference { FilePath: { } path } && Starts(Path.GetFileNameWithoutExtension(path), Network);

    private static bool Starts(string name, IReadOnlyList<string> prefixes)
    {
        foreach (var prefix in prefixes)
        {
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    #endregion

    #region Reading

    /// <summary>
    /// Reads the metadata of an assembly, and nothing else of it - once.
    /// </summary>
    /// <remarks>
    /// <see cref="MetadataReference.CreateFromFile(string, MetadataReferenceProperties, DocumentationProvider)" />
    /// copies the whole file into native memory - its IL and its precompiled
    /// code as well - and keeps it for as long as the reference lives, which
    /// here is the life of the process. Over the three hundred assemblies a
    /// lambda was once handed that came to ninety megabytes, of which the
    /// compiler reads the metadata alone: a reference is compiled against,
    /// never run. Mapping the files instead would cost as little memory but
    /// hold every one of them open.
    ///
    /// With the documentation of the contracts, which is what the editor
    /// shows of Workspace, Resources, Secret and Database - written beside
    /// the assembly as it is built. The framework's is not read: the editor
    /// does without it, and it would be read into memory for good.
    /// </remarks>
    private static MetadataReference ReferenceOf(string assembly) => Read.GetOrAdd(assembly, static path =>
    {
        using var stream = File.OpenRead(path);

        var module = ModuleMetadata.CreateFromStream(stream, PEStreamOptions.PrefetchMetadata);

        var documentation = Path.ChangeExtension(path, ".xml");

        var documented = Path.GetFileNameWithoutExtension(path) == Contracts && File.Exists(documentation)
            ? ContractDocumentation.Read(documentation)
            : null;

        return AssemblyMetadata.Create(module).GetReference(documented, filePath: path);
    });

    /// <summary>
    /// The names of the assemblies an assembly references, read off its
    /// metadata - nothing where it cannot be read.
    /// </summary>
    internal static IReadOnlyList<string> ReferencesOf(string assembly)
    {
        try
        {
            using var stream = File.OpenRead(assembly);

            using var pe = new PEReader(stream);

            var metadata = pe.GetMetadataReader();

            return [.. metadata.AssemblyReferences.Select(h => metadata.GetString(metadata.GetAssemblyReference(h).Name))];
        }
        catch (Exception e) when (e is IOException or BadImageFormatException or InvalidOperationException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// Every assembly the runtime resolves for this application - a superset
    /// of what is loaded at any given moment - and which of them are .NET's.
    /// </summary>
    private static TrustedAssemblies ReadTrusted()
    {
        var assemblies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in TrustedPaths())
        {
            assemblies.TryAdd(Path.GetFileNameWithoutExtension(path), path);
        }

        return new TrustedAssemblies(assemblies, FrameworkOf(assemblies));
    }

    private static IEnumerable<string> TrustedPaths()
    {
        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string trusted && trusted.Length > 0)
        {
            return trusted.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        }

        return AppDomain.CurrentDomain.GetAssemblies()
                        .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location))
                        .Select(a => a.Location);
    }

    /// <summary>
    /// Which of the assemblies are .NET's, by their names.
    /// </summary>
    /// <remarks>
    /// On a shared framework, .NET is what lies beside the core library. An
    /// application that carries .NET along (self-contained) has it in its own
    /// directory, among everything else: there, its deps file says which came
    /// with the runtime pack. Nothing is .NET's where neither says, and no
    /// lambda compiles - rather than every assembly of the process being
    /// taken for the framework's.
    /// </remarks>
    private static HashSet<string> FrameworkOf(IReadOnlyDictionary<string, string> assemblies)
    {
        var core = Path.GetDirectoryName(typeof(object).Assembly.Location);

        if (!string.IsNullOrEmpty(core) && !SameDirectory(core, AppContext.BaseDirectory))
        {
            return new HashSet<string>(assemblies.Where(a => SameDirectory(Path.GetDirectoryName(a.Value), core)).Select(a => a.Key), StringComparer.OrdinalIgnoreCase);
        }

        var deps = (AppContext.GetData("APP_CONTEXT_DEPS_FILES") as string)?.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries) ?? [];

        return new HashSet<string>(deps.Where(File.Exists).SelectMany(RuntimePackOf).Where(assemblies.ContainsKey), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The assemblies a deps file says came with the runtime pack of .NET.
    /// </summary>
    internal static IReadOnlyList<string> RuntimePackOf(string deps)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(deps));

        if (!document.RootElement.TryGetProperty("targets", out var targets))
        {
            return [];
        }

        var names = new List<string>();

        foreach (var target in targets.EnumerateObject())
        {
            foreach (var library in target.Value.EnumerateObject().Where(l => l.Name.StartsWith(RuntimePack, StringComparison.Ordinal)))
            {
                if (library.Value.TryGetProperty("runtime", out var runtime))
                {
                    names.AddRange(runtime.EnumerateObject().Select(f => Path.GetFileNameWithoutExtension(f.Name)));
                }
            }
        }

        return names;
    }

    private static bool SameDirectory(string? one, string other)
        => one != null && string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(one)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(other)),
                                        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>
    /// The assemblies of the process by their names, and which are .NET's.
    /// </summary>
    private sealed record TrustedAssemblies(IReadOnlyDictionary<string, string> Assemblies, IReadOnlySet<string> Framework);

    #endregion

}
