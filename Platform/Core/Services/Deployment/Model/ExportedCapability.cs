using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Capabilities.Agent;
using GenHTTP.Lambda.Integrations.Sqlite;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Deployment.Compilation;

namespace GenHTTP.Lambda.Services.Deployment.Model;

/// <summary>
/// A capability as a project exported from a lambda has it: the member its
/// code names, what that is typed by there, and what implements it.
/// </summary>
/// <remarks>
/// The member is typed as on the platform, so the code compiles the same in
/// both places (see the steering of publishing) - but for the database, which
/// a project keeps in a SQLite file whatever kept it on the platform, so it
/// is typed by SQLite's connection, which code written against any
/// connection compiles with.
/// </remarks>
/// <param name="Id">The id of the capability</param>
/// <param name="Member">The member its code names, or nothing for one that is only what the lambda is compiled with</param>
/// <param name="TypeName">What the member is typed by, as C# writes it in the project</param>
/// <param name="Description">What is said of the member where it is declared</param>
/// <param name="Export">What the project carries for it</param>
/// <param name="Namespaces">What the project imports into every file for it</param>
/// <param name="Types">The types it brings that code may name without their namespace (see <see cref="CapabilityUse.TypesOf"/>)</param>
public sealed record ExportedCapability(string Id, string? Member, string? TypeName, string Description, CapabilityExport Export, IReadOnlyList<string> Namespaces,
                                        IReadOnlySet<string> Types)
{

    #region Known

    /// <summary>
    /// The capabilities of the platform's own, as a project has them - what a
    /// project is packed with where nothing else is said.
    /// </summary>
    /// <remarks>
    /// Made when asked, as what they carry is read: see <see cref="BuiltInExports"/>.
    /// </remarks>
    public static IReadOnlyList<ExportedCapability> BuiltIn => [.. CapabilityIds.BuiltIn.Select(Known).OfType<ExportedCapability>()];

    /// <summary>
    /// A capability installed on the platform, as a project has it.
    /// </summary>
    public static ExportedCapability Of(ICapability capability)
    {
        if (CapabilityIds.IsBuiltIn(capability.Id) && Known(capability.Id) is { } known)
        {
            return known;
        }

        var binding = capability.Compilation.Binding;

        return new ExportedCapability(capability.Id, binding?.MemberName, binding != null ? SourceBuilder.TypeName(binding.ContractType) : null,
                                      $"{capability.Info.Name}: {capability.Info.Summary}", capability.Export, capability.Compilation.Namespaces,
                                      CapabilityUse.TypesOf(capability));
    }

    /// <remarks>
    /// Their contracts are in the assembly every lambda compiles against, so
    /// they bring no type of their own.
    /// </remarks>
    private static ExportedCapability? Known(string id) => id switch
    {
        CapabilityIds.Workspace => new(id, LambdaSurface.Workspace, "ILambdaWorkspace", "What the app writes, kept in workspace/ in the directory it runs in.",
                                       BuiltInExports.Workspace, [], NoTypes),
        CapabilityIds.Secrets => new(id, LambdaSurface.Secret, "ILambdaSecrets", "The secrets it reads, which are environment variables here.",
                                     BuiltInExports.Secrets, [], NoTypes),
        CapabilityIds.Database => new(id, LambdaSurface.Database, "ILambdaDatabase<SqliteConnection>",
                                      "What the app keeps its records in: a SQLite file in database/, made empty the first time it connects.",
                                      BuiltInExports.Database, SqliteDatabase.Binding.Namespaces, NoTypes),
        CapabilityIds.Agent => new(id, LambdaSurface.Agent, "ILambdaAgent",
                                   "Built-in AI agent tasks (local stand-in; wire your own ILambdaAgent implementation when running outside GenHTTP Lambda).",
                                   BuiltInExports.Agent, ["GenHTTP.Lambda.Capabilities.Agent"], AgentTypes),
        _ => null
    };

    private static readonly IReadOnlySet<string> NoTypes = new HashSet<string>();

    private static readonly IReadOnlySet<string> AgentTypes = typeof(ILambdaAgent).Assembly
        .GetExportedTypes()
        .Where(t => !t.IsNested && t.Namespace == typeof(ILambdaAgent).Namespace)
        .Select(t => t.Name.Contains('`') ? t.Name[..t.Name.IndexOf('`')] : t.Name)
        .ToHashSet(StringComparer.Ordinal);

    #endregion

    #region Functionality

    /// <summary>
    /// Whether code uses it: names its member, a type of its own, or one of
    /// its namespaces - as a lambda's capabilities are said to be used
    /// (<see cref="CapabilityUse"/>).
    /// </summary>
    /// <remarks>
    /// Read off the names, as the rest of what a project references is: a
    /// member named where it means something else of the author's own only
    /// adds what the project would not have needed.
    /// </remarks>
    internal bool IsUsedBy(CodeNames code) => CapabilityUse.Names(Id, Member, Namespaces, Types, code);

    #endregion

}
