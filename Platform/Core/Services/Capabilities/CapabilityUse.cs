using System.Text.RegularExpressions;

using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Services.Databases;
using GenHTTP.Lambda.Services.Deployment.Compilation;
using GenHTTP.Lambda.Services.Deployment.Model;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// Whether code uses a capability: by its member, a namespace of its, or -
/// for connecting - what the code guard finds connecting.
/// </summary>
/// <remarks>
/// A guess good enough to tell an owner and an agent which capabilities the
/// code needs, and to leave out of a project what it does not - the compiler
/// is what decides. Asked by the export and by what a lambda's capabilities
/// are said to be alike, so the two cannot differ; read once a version (see
/// VersionFactsCache), and for a feature, whose code changes, when asked.
/// </remarks>
internal static class CapabilityUse
{

    /// <summary>
    /// The ids of the given capabilities that code uses.
    /// </summary>
    /// <param name="compiled">The files of the code that are compiled</param>
    /// <param name="connects">Whether it connects to other servers, where that was read already - it takes parsing</param>
    public static IReadOnlySet<string> UsedBy(IEnumerable<ICapability> capabilities, IReadOnlyList<LambdaFile> compiled, bool? connects = null)
    {
        var code = string.Join('\n', compiled.Where(f => f.IsCompiled).Select(f => f.Code));

        var used = new HashSet<string>(StringComparer.Ordinal);

        foreach (var capability in capabilities)
        {
            var uses = capability.Id == CapabilityIds.Connectivity
                ? connects ??= CodeGuard.Connects(compiled)
                : Names(capability.Id, capability.Compilation.Binding?.MemberName, capability.Compilation.Namespaces, code);

            if (uses)
            {
                used.Add(capability.Id);
            }
        }

        return used;
    }

    /// <summary>
    /// Whether the code names a capability by its member or a namespace of its.
    /// </summary>
    public static bool Names(string capability, string? member, IReadOnlyList<string> namespaces, string code)
    {
        // the database as before: by what connects to it, or SQLite named
        if (capability == CapabilityIds.Database)
        {
            return DatabaseService.Uses(code) || code.Contains("Sqlite", StringComparison.Ordinal);
        }

        // a member named by itself - Workspace, not context.Workspace
        return (member != null && Regex.IsMatch(code, $@"(?<![\w.]){Regex.Escape(member)}\b"))
            || namespaces.Any(n => code.Contains(n, StringComparison.Ordinal));
    }

}
