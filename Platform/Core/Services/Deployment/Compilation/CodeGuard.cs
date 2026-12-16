using GenHTTP.Lambda.Services.Deployment.Model;

using Microsoft.CodeAnalysis;

namespace GenHTTP.Lambda.Services.Deployment.Compilation;

/// <summary>
/// Rejects snippets that reach for capabilities a hosted lambda has no business
/// using: the file system of the host, other processes, or the reflection APIs
/// that would route around those rules - and, unless the lambda may, other
/// servers: HttpClient, sockets, WebSocket clients, mail.
/// </summary>
/// <remarks>
/// The door to the guard, which is six passes of its own: the features of C#
/// not available on this platform (<see cref="FeatureGuard"/>) and what is
/// written, read before anything is compiled (<see cref="SyntaxGuard"/>), and what only
/// the compiler can tell - what the code reaches as the compiler resolved it,
/// however it is spelled (<see cref="HostGuard"/> on <see cref="CodeReach"/>),
/// a database connection or context of the lambda's own
/// (<see cref="DatabaseGuard"/>), a task waited for rather than awaited
/// (<see cref="WaitingGuard"/>) and, where the lambda may not connect to other
/// servers, what would connect on its behalf (<see cref="ConnectivityGuard"/>,
/// which also holds the names and namespaces the first pass refuses for it).
/// The first pass decides by name and can be gone around; it stays for the
/// messages it gives before anything is compiled, and decides nothing the
/// pass on what is reached does not.
/// </remarks>
/// <remarks>
/// This is governance, not a sandbox - the compiled code still runs in process.
/// The second half of the story is <see cref="ReferenceProvider" />, which simply
/// does not hand the compiler the assemblies that would make most of this reachable.
/// </remarks>
public static class CodeGuard
{

    /// <summary>
    /// The id of a refusal for want of connectivity, so the editor and an agent can
    /// tell it from the rest.
    /// </summary>
    public const string ConnectivityId = ConnectivityGuard.Id;

    #region Functionality

    /// <summary>
    /// Whether the given name would be rejected in a snippet. Used to keep the
    /// suggestions of the editor in sync with what the guard allows.
    /// </summary>
    public static bool IsBanned(string name) => SyntaxGuard.IsBanned(name);

    /// <summary>
    /// Every name the code declares for itself, which the guard leaves alone
    /// whatever it is called.
    /// </summary>
    public static HashSet<string> Declared(SyntaxNode root) => SyntaxGuard.Declared(root);

    /// <summary>
    /// Inspects a parsed file as it is written, before anything is compiled,
    /// and returns a message for every rule it breaks.
    /// </summary>
    /// <param name="declared">What the code declares across all of its files, see <see cref="Declared"/></param>
    /// <param name="connectivity">Whether the lambda may connect to other servers</param>
    public static IReadOnlyList<CompilationDiagnostic> Inspect(SyntaxNode root, IReadOnlySet<string>? declared = null, bool connectivity = true)
        => SyntaxGuard.Inspect(root, declared, connectivity);

    /// <summary>
    /// The features of C# not available on this platform that a parsed file
    /// uses - directives, unsafe code, aliases and the like - each refused
    /// where it is written.
    /// </summary>
    /// <remarks>
    /// Asked before whether the file parses: a directive may be why it does
    /// not (<c>#error</c>, a branch of <c>#if</c>).
    /// </remarks>
    public static IReadOnlyList<CompilationDiagnostic> Unavailable(SyntaxNode root) => FeatureGuard.Inspect(root);

    /// <summary>
    /// Inspects what needs the compiler to tell: what the code reaches, by the
    /// platform's policy and the surfaces of the capabilities, a connection
    /// made without naming its type, a task waited for rather than awaited, a
    /// context of Entity Framework that is not on the lambda's connection.
    /// </summary>
    /// <param name="gate">What the lambda may use of the capabilities, and what it may not</param>
    internal static IReadOnlyList<CompilationDiagnostic> InspectCompilation(Microsoft.CodeAnalysis.Compilation compilation, CapabilityGate gate)
    {
        var surfaces = SurfaceGuard.Of(gate);

        return [.. HostGuard.Inspect(compilation, CodeReach.Of(compilation), surfaces), .. surfaces.InspectImports(compilation),
            .. DatabaseGuard.InspectConstruction(compilation), .. WaitingGuard.Inspect(compilation),
            .. DatabaseGuard.InspectEntityFramework(compilation), .. DatabaseGuard.InspectMigrations(compilation)];
    }

    /// <summary>
    /// Why a type is refused to a lambda wherever it turns up - as what a
    /// call returns too - by the platform's policy, or nothing where it is not.
    /// </summary>
    /// <remarks>
    /// For what a capability's contract hands the code, which it names
    /// nowhere: checked as the platform starts, where nothing is compiled.
    /// </remarks>
    internal static string? RefusedAnywhere(Type type) => HostGuard.RefusedAnywhere(type);

    /// <summary>
    /// Whether the code of a version reaches for what connects to other
    /// servers, as far as what is written tells - for the overview of a
    /// version, not a check.
    /// </summary>
    public static bool Connects(IEnumerable<LambdaFile> files) => ConnectivityGuard.Connects(files);

    /// <summary>
    /// Every entry of the guard's lists - namespaces, types, members - that
    /// resolves to nothing a lambda may be compiled against, whatever keeps
    /// its database and whatever it may use: empty while the lists are up to
    /// date with what lambdas compile against.
    /// </summary>
    /// <summary>
    /// Every entry of the surfaces of these capabilities that resolves to
    /// nothing lambdas granted them compile against, or to something else.
    /// </summary>
    public static IReadOnlyList<string> Unresolved(IReadOnlyList<GenHTTP.Lambda.Api.Capabilities.ICapability> capabilities) => SurfaceGuard.Unresolved(capabilities);

    public static IReadOnlyList<string> Unresolved()
        => HostGuard.Unresolved(Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create("policy", references: ReferenceProvider.Resolve()));

    #endregion

}
