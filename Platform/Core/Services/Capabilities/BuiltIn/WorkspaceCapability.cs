using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Api.Files;
using GenHTTP.Lambda.Capabilities;
using GenHTTP.Lambda.Infrastructure;
using GenHTTP.Lambda.Services.Data;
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
public sealed class WorkspaceCapability(IWorkspaceVault vault, IDatabaseVault databases, IDataAllowance allowance, IFileProvider files) : IStatefulCapability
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
    public CapabilityCompilation Compilation { get; } = new([], [], CapabilitySurface.Contract, new CapabilityBinding("Workspace", typeof(ILambdaWorkspace)));

    public CapabilityExport Export => BuiltInExports.Workspace;

    public bool EnabledByDefault => true;

    public string Guide(CapabilityGuideContext context) => $$"""
        The lambda's private files, as data: shared by every version, copied for a feature; switched off by the owner, every member throws. Workspace.ReadTextAsync / WriteTextAsync, ReadBytesAsync / WriteBytesAsync, ExistsAsync, DeleteAsync, ListAsync, FoldersAsync, CreateFolderAsync; Files(folder) serves it - Workspace.Files("uploads") for what users uploaded. No Append, no path: nothing else on disk is reachable. From outside: upload_file, list_files, delete_file, or for a large file PUT {{context.Home}}api/v1/lambdas/{privateKey}/files/{path}/content with the file as the body (curl -T), the path's slashes as %2F.{{BuiltInGuides.Added(files, context)}}
        """;

    #endregion

    #region Binding

    /// <remarks>
    /// Its room is read as it is written to, through the tier the lambda has
    /// then, and whether it is switched on as it is called.
    /// </remarks>
    public object? Bind(DataScope scope)
        => vault.Bind(scope.LambdaId, scope.FeatureId, c => allowance.BytesOfAsync(scope.LambdaId, c),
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

    /// <remarks>
    /// Its files are counted, and measured in the blocks they take (see
    /// <see cref="WorkspaceLimits"/>); its room is what the database leaves of
    /// the lambda's.
    /// </remarks>
    public async ValueTask<CapabilityUsage> UsageAsync(DataScope scope, CancellationToken cancellation = default)
    {
        var entries = await files.ListAsync(scope, cancellation);

        var room = Math.Max(0, await allowance.BytesOfAsync(scope.LambdaId, cancellation) - await databases.SizeOfAsync(scope.LambdaId, scope.FeatureId, cancellation));

        return new CapabilityUsage(WorkspacePaths.Measure(entries), entries.Count(e => !e.Folder), room);
    }

    #endregion

}
