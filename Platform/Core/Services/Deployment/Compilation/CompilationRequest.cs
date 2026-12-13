using System.Data.Common;

using GenHTTP.Lambda.Api.Databases;
using GenHTTP.Lambda.Services.Deployment.Model;

using Microsoft.EntityFrameworkCore;

namespace GenHTTP.Lambda.Services.Deployment.Compilation;

/// <summary>
/// What the compiler needs to build a snippet.
/// </summary>
/// <param name="Files">The source files as written by the user</param>
/// <param name="Resources">The directory the lambda's resources were written to</param>
/// <param name="AssemblyDirectory">Where the generated assembly is written to</param>
/// <param name="Name">A readable prefix for the generated namespace and assembly</param>
/// <param name="Run">Whether the result should be loaded and invoked, or only checked</param>
/// <param name="Settings">The capabilities the lambda may use, and those its owner switched off</param>
/// <param name="Binding">How the lambda is bound to its database, as the database integration says</param>
/// <param name="Gate">What it is compiled with of the capabilities, as the settings say - see <see cref="CapabilityGate"/></param>
/// <param name="Connections">What remembers what the lambda is handed, so it can be taken back - where it is to run</param>
/// <param name="Bound">What implements each of the members, by name, once it runs</param>
/// <param name="Context">What a context of Entity Framework is configured with on its connection, once it runs</param>
internal sealed record CompilationRequest(IReadOnlyList<LambdaFile> Files, string Resources, string AssemblyDirectory, string Name, bool Run,
                                          BuildSettings Settings, DatabaseBinding Binding, CapabilityGate Gate,
                                          LambdaConnections? Connections = null, IReadOnlyDictionary<string, object>? Bound = null,
                                          Action<DbContextOptionsBuilder, DbConnection>? Context = null)
{

    /// <summary>
    /// What the code reaches of the platform's by name, see <see cref="LambdaSurface"/>.
    /// </summary>
    public IReadOnlyList<LambdaMember> Members => Gate.Members;

    /// <summary>
    /// What every file of the lambda imports: what every lambda does, and the
    /// namespaces of what it may use.
    /// </summary>
    public IReadOnlyList<string> Imports => [.. ModuleCatalog.Imports, .. Gate.Namespaces];

}
