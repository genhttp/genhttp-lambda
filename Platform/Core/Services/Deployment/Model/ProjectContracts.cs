using System.Reflection;

using GenHTTP.Lambda.Capabilities;

namespace GenHTTP.Lambda.Services.Deployment.Model;

/// <summary>
/// How a project written from a lambda - an export, a published source, a
/// clone of its repository - gets the contracts its code compiles against
/// (<c>GenHTTP.Lambda.Capabilities</c>): their package, or their source.
/// </summary>
/// <remarks>
/// <para>
/// The package where it is on NuGet at the version of this build, which is
/// the case for a release only: its images and its packages are built with
/// the contracts published (<c>-p:LambdaContractsPublished=true</c>, which
/// only the release sets), so a host of its own exports as the images do.
/// Every other build - main, a pull request, somebody's checkout -
/// writes the very same files into <c>Platform/Contracts/</c>, taken from the
/// assembly, so the project opens without a package that may not exist.
/// </para>
/// <para>
/// The same interfaces either way, in the same namespace, so the code of the
/// lambda does not change between the two.
/// </para>
/// </remarks>
/// <param name="Version">The version of the package referenced, or nothing where the sources are written instead</param>
public sealed record ProjectContracts(string? Version)
{
    /// <summary>
    /// The name of the package, and of the assembly the platform compiles
    /// lambdas against.
    /// </summary>
    public const string Package = "GenHTTP.Lambda.Capabilities";

    /// <summary>
    /// The sources of the contracts, written into the project.
    /// </summary>
    public static ProjectContracts Sources { get; } = new((string?)null);

    /// <summary>
    /// As this build of the platform writes them: the package where the
    /// contracts were published with it, the sources otherwise.
    /// </summary>
    public static ProjectContracts OfThisBuild { get; } = Decide();

    /// <summary>
    /// The package at the given version.
    /// </summary>
    public static ProjectContracts Referencing(string version) => new(version);

    /// <summary>
    /// The version of the contracts this platform was built with.
    /// </summary>
    public static string BuiltVersion { get; } = typeof(ILambdaWorkspace).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
                                              ?? typeof(ILambdaWorkspace).Assembly.GetName().Version?.ToString(3)
                                              ?? "0.0.0";

    private static ProjectContracts Decide()
    {
        var published = typeof(ProjectContracts).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                                                         .Any(a => a.Key == "LambdaContractsPublished" && a.Value == "true");

        return published ? Referencing(BuiltVersion) : Sources;
    }

}
