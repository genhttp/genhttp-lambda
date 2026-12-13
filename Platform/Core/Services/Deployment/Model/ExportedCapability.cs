using System.Text.RegularExpressions;

using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Integrations.Sqlite;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Databases;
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
public sealed record ExportedCapability(string Id, string? Member, string? TypeName, string Description, CapabilityExport Export, IReadOnlyList<string> Namespaces)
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
                                      $"{capability.Info.Name}: {capability.Info.Summary}", capability.Export, capability.Compilation.Namespaces);
    }

    private static ExportedCapability? Known(string id) => id switch
    {
        CapabilityIds.Workspace => new(id, LambdaSurface.Workspace, "ILambdaWorkspace", "What the app writes, kept in workspace/ in the directory it runs in.",
                                       BuiltInExports.Workspace, []),
        CapabilityIds.Secrets => new(id, LambdaSurface.Secret, "ILambdaSecrets", "The secrets it reads, which are environment variables here.",
                                     BuiltInExports.Secrets, []),
        CapabilityIds.Database => new(id, LambdaSurface.Database, "ILambdaDatabase<SqliteConnection>",
                                      "What the app keeps its records in: a SQLite file in database/, made empty the first time it connects.",
                                      BuiltInExports.Database, SqliteDatabase.Binding.Namespaces),
        _ => null
    };

    #endregion

    #region Functionality

    /// <summary>
    /// Whether code uses it: names its member, or one of its namespaces.
    /// </summary>
    /// <remarks>
    /// Read off the text, as the rest of what a project references is: a
    /// member named where it means something else of the author's own only
    /// adds what the project would not have needed.
    /// </remarks>
    public bool IsUsedBy(string code)
    {
        // the database as before: by what connects to it, or SQLite named
        if (Id == CapabilityIds.Database)
        {
            return DatabaseService.Uses(code) || code.Contains("Sqlite", StringComparison.Ordinal);
        }

        // a member named by itself - Workspace, not context.Workspace
        return (Member != null && Regex.IsMatch(code, $@"(?<![\w.]){Regex.Escape(Member)}\b"))
            || Namespaces.Any(n => code.Contains(n, StringComparison.Ordinal));
    }

    #endregion

}
