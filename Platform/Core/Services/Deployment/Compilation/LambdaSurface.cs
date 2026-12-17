using GenHTTP.Lambda.Api.Databases;
using GenHTTP.Lambda.Capabilities;
using GenHTTP.Lambda.Capabilities.Serialization;

namespace GenHTTP.Lambda.Services.Deployment.Compilation;

/// <summary>
/// What the code of a lambda reaches of the platform's by name: its
/// workspace, its resources, its serializer, its secrets and its database.
/// </summary>
/// <remarks>
/// The database is typed by the connection its integration hands out
/// (<see cref="DatabaseBinding.Connection"/>), so code that names the
/// connection of the library it is kept with goes on compiling where that
/// library keeps it.
/// </remarks>
internal static class LambdaSurface
{

    internal const string Workspace = "Workspace";

    internal const string Resources = "Resources";

    internal const string Serializer = "Serializer";

    internal const string Secret = "Secret";

    internal const string Database = "Database";

    internal const string Agent = "Agent";

    /// <summary>
    /// What the resources were called before, which code written then still
    /// says - in the top-level code of lambda.cs, where it does not clash with
    /// the Files module's type of that name.
    /// </summary>
    internal const string Assets = "Assets";

    #region Functionality

    /// <summary>
    /// Every member a lambda bound to its database this way is compiled with.
    /// </summary>
    internal static IReadOnlyList<LambdaMember> Of(DatabaseBinding binding) =>
    [
        new(Workspace, typeof(ILambdaWorkspace)),
        new(Resources, typeof(ILambdaResources)),
        new(Serializer, typeof(ILambdaSerialization)),
        new(Secret, typeof(ILambdaSecrets)),
        new(Database, typeof(ILambdaDatabase<>).MakeGenericType(binding.Connection))
    ];

    #endregion

}
