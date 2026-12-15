using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Infrastructure;

namespace GenHTTP.Lambda.Services.Deployment;

/// <summary>
/// What a project exported from a lambda carries for each capability of the
/// platform's own: the stand-ins of <c>Platform/Capabilities/</c>.
/// </summary>
/// <remarks>
/// Said once, for the capabilities and for what packs a project without a
/// platform at hand - the tests of the packer. A project keeps its records in
/// a SQLite file, whatever kept them on the platform. Read from the assembly
/// each time a project is packed, as the packer's own files are, and not
/// held: nothing needs them in between.
/// </remarks>
internal static class BuiltInExports
{

    internal static CapabilityExport Database => new(
        [new CapabilityPackage(ProjectPacker.SqlitePackage, ProjectPacker.SqliteVersion)],
        [new CapabilityFile("LocalDatabase.cs", ExportTemplates.Read("LocalDatabase.cs"))],
        "new LocalDatabase(Path.Combine(\"database\", \"database.db\"))"
    );

    internal static CapabilityExport Workspace => new(
        [],
        [new CapabilityFile("LocalWorkspace.cs", ExportTemplates.Read("LocalWorkspace.cs"))],
        "new LocalWorkspace(\"workspace\")"
    );

    internal static CapabilityExport Secrets => new(
        [],
        [new CapabilityFile("LocalSecrets.cs", ExportTemplates.Read("LocalSecrets.cs"))],
        "new LocalSecrets()"
    );

    internal static CapabilityExport Agent => new(
        [],
        [new CapabilityFile("LocalAgent.cs", ExportTemplates.Read("LocalAgent.cs"))],
        "new LocalAgent()"
    );

}
