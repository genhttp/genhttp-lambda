using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Capabilities;
using GenHTTP.Lambda.Infrastructure;
using GenHTTP.Lambda.Services.Databases;
using GenHTTP.Lambda.Services.Deployment;
using GenHTTP.Lambda.Services.Workspace;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// The workspace of a lambda: a private folder for the files it keeps,
/// reached through <c>Workspace</c>.
/// </summary>
/// <remarks>
/// On unless its owner switched it off, since every lambda always had one. It
/// shares the room of the lambda's data with its database.
/// </remarks>
public sealed class WorkspaceCapability(IWorkspaceVault vault, IDatabaseVault databases) : IStatefulCapability
{

    #region Description

    public string Id => CapabilityIds.Workspace;

    public CapabilityInfo Info { get; } = new(
        "Workspace",
        "A private folder of the lambda's own for the files it keeps - uploads, large inputs - reached through Workspace.",
        "What your app saved",
        "Your app keeps files - uploads, pictures, documents - in a place of its own.",
        BuiltIn: true,
        Defaults: BuiltInRules.Everywhere
    );

    /// <remarks>
    /// Its contract is in the assembly every lambda is handed for its
    /// resources, so the member alone is what a lambda that may not keep files
    /// goes without.
    /// </remarks>
    public CapabilityCompilation Compilation { get; } = new([], [], new CapabilityBinding("Workspace", typeof(ILambdaWorkspace)));

    public CapabilityExport Export => BuiltInExports.Workspace;

    public bool EnabledByDefault => true;

    public string Guide(CapabilityGuideContext context)
        => "A private folder for the files the lambda keeps - uploads, large inputs: `await Workspace.WriteBytesAsync(\"uploads/a.png\", bytes)`, "
         + "`await Workspace.ReadTextAsync(\"notes.txt\")`, `Workspace.Files(\"uploads\")` to serve them. It shares the room of the lambda's data "
         + "with its database. See platform_guide, workspace.";

    #endregion

    #region Binding

    /// <remarks>
    /// Its room is read as it is written to, through the tier the lambda has
    /// then, and whether it is switched on as it is called.
    /// </remarks>
    public object? Bind(DataScope scope)
        => vault.Bind(scope.LambdaId, scope.FeatureId, databases.DataRoomFor(scope.LambdaId, scope.FeatureId),
                      c => databases.SizeOfAsync(scope.LambdaId, scope.FeatureId, c));

    #endregion

    #region Data

    /// <remarks>
    /// Nothing to prepare: a folder is made by the first file written to it.
    /// </remarks>
    public ValueTask ActivateAsync(DataScope scope, CancellationToken cancellation = default) => ValueTask.CompletedTask;

    public ValueTask DeactivateAsync(long lambdaId, CancellationToken cancellation = default) => vault.DeleteAllAsync(lambdaId, cancellation);

    public ValueTask CopyAsync(DataScope source, DataScope target, CancellationToken cancellation = default)
        => vault.CopyAsync(source.LambdaId, BuiltInScopes.CopyTarget(source, target), cancellation);

    public ValueTask DeleteScopeAsync(DataScope scope, CancellationToken cancellation = default)
        => vault.RemoveCopyAsync(scope.LambdaId, BuiltInScopes.Copy(scope), cancellation);

    public ValueTask DeleteAllAsync(long lambdaId, CancellationToken cancellation = default) => vault.DeleteAllAsync(lambdaId, cancellation);

    public async ValueTask<CapabilityUsage> UsageAsync(DataScope scope, CancellationToken cancellation = default)
        => new(await vault.SizeOfAsync(scope.LambdaId, scope.FeatureId, cancellation));

    #endregion

}
