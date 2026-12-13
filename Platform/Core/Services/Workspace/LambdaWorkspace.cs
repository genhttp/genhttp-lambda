using GenHTTP.Api.Content.IO;

using GenHTTP.Lambda.Infrastructure;
using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Files;
using GenHTTP.Lambda.Capabilities;
using GenHTTP.Lambda.Services.Data;

namespace GenHTTP.Lambda.Services.Workspace;

/// <summary>
/// The workspace as a running lambda reads and writes it - <c>Workspace</c>
/// in its code: the files integration behind the rules a lambda is held to.
/// </summary>
/// <remarks>
/// <para>
/// What the code is handed for its workspace, so the code is the same
/// whatever keeps its files - and in a project exported from it, where a
/// folder does - and the rules are written once: an upload by the owner is
/// held to the same room in the same way.
/// </para>
/// <para>
/// Only the room is limited, counted in blocks as <see cref="WorkspaceLimits"/>
/// explains: what everything in the workspace takes, measured as it is
/// written, and what the database takes beside it, together within the room
/// of the lambda's data as its tier allows it now. A write that takes no more
/// room than what it replaces goes through even past the quota, which is where
/// a workspace is once its lambda leaves the tier that filled it: it can still
/// rewrite what it holds, only not grow. Reading never makes anything.
/// </para>
/// <para>
/// Every function is awaited first; the plain calls code written before makes
/// are the same functions through <see cref="Synchronous"/>, which waits for
/// nothing where the integration answers at once. What it throws is what code
/// reading files expects - a file that is not there, a name outside, a
/// workspace that is full - with what to do about it, which is what the log
/// then says.
/// </para>
/// </remarks>
/// <param name="room">The room of the lambda's data, as its tier allows it now</param>
/// <param name="beside">The room the rest of its data - its database - takes</param>
/// <param name="enabled">Whether its owner left the workspace on, as it was when the lambda was built</param>
internal sealed class LambdaWorkspace(IFileProvider files, IWorkspaceVault vault, DataScope scope, Func<CancellationToken, ValueTask<long>> room,
                                      Func<CancellationToken, ValueTask<long>> beside, bool enabled) : ILambdaWorkspace, ISeverable
{
    private Bound? _bound = new(files, vault, room, beside);

    /// <summary>
    /// What leads to the platform, which a severed workspace has let go of.
    /// </summary>
    private sealed record Bound(IFileProvider Files, IWorkspaceVault Vault, Func<CancellationToken, ValueTask<long>> Room, Func<CancellationToken, ValueTask<long>> Beside);

    #region Awaited

    public ValueTask<bool> ExistsAsync(string name, CancellationToken cancellation = default) => ExistsInAsync(Live(), name, cancellation);

    public ValueTask<byte[]> ReadBytesAsync(string name, CancellationToken cancellation = default) => ReadAsync(Live(), name, cancellation);

    public ValueTask WriteBytesAsync(string name, byte[] content, CancellationToken cancellation = default) => WriteAsync(Live(), name, content, cancellation);

    public ValueTask DeleteAsync(string name, CancellationToken cancellation = default) => DeleteAsync(Live(), name, cancellation);

    public ValueTask<string[]> ListAsync(CancellationToken cancellation = default) => ListAsync(Live(), cancellation);

    public ValueTask<string[]> FoldersAsync(CancellationToken cancellation = default) => FoldersAsync(Live(), cancellation);

    public ValueTask CreateFolderAsync(string name, CancellationToken cancellation = default) => CreateFolderAsync(Live(), name, cancellation);

    #endregion

    #region Plain

    public bool Exists(string name) => Synchronous.Run(() => ExistsAsync(name, CancellationToken.None));

    public byte[] ReadBytes(string name) => Synchronous.Run(() => ReadBytesAsync(name, CancellationToken.None));

    public void WriteBytes(string name, byte[] content) => Synchronous.Run(() => WriteBytesAsync(name, content, CancellationToken.None));

    public void Delete(string name) => Synchronous.Run(() => DeleteAsync(name, CancellationToken.None));

    public string[] List() => Synchronous.Run(() => ListAsync(CancellationToken.None));

    public string[] Folders() => Synchronous.Run(() => FoldersAsync(CancellationToken.None));

    public void CreateFolder(string name) => Synchronous.Run(() => CreateFolderAsync(name, CancellationToken.None));

    #endregion

    #region Serving

    public IResourceTree Tree() => Synchronous.Run(() => TreeAsync(Live(), null, CancellationToken.None));

    public IResourceTree Tree(string folder)
        => Synchronous.Run(() => TreeAsync(Live(), folder ?? throw new ArgumentException("The name of a workspace file must not be empty.", nameof(folder)), CancellationToken.None));

    #endregion

    #region Functionality

    public void Sever() => _bound = null;

    /// <summary>
    /// What the workspace works with - unless its owner switched it off, or
    /// the platform it belonged to is gone.
    /// </summary>
    /// <remarks>
    /// A workspace switched off is still there for the code that names it,
    /// which compiles, but every member refuses with the reason and the way
    /// to switch it on - which is what the stack trace in the log then says.
    /// </remarks>
    private Bound Live()
    {
        if (!enabled)
        {
            throw new InvalidOperationException(DataKinds.WorkspaceOff);
        }

        return _bound ?? throw new InvalidOperationException("The workspace of this lambda is not available here.");
    }

    private async ValueTask<bool> ExistsInAsync(Bound bound, string name, CancellationToken cancellation)
        => await bound.Files.FindAsync(scope, Resolve(name), cancellation) is { Folder: false };

    private async ValueTask<byte[]> ReadAsync(Bound bound, string name, CancellationToken cancellation)
        => await bound.Files.ReadAsync(scope, Resolve(name), cancellation) ?? throw new FileNotFoundException($"There is no file called '{name}' in the workspace.", name);

    private async ValueTask WriteAsync(Bound bound, string name, byte[] content, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(content);

        var path = Resolve(name);

        await ReserveAsync(bound, path, content.Length, cancellation);

        try
        {
            await bound.Files.WriteAsync(scope, path, content, cancellation);
        }
        finally
        {
            bound.Vault.Changed(scope.LambdaId, scope.FeatureId);
        }
    }

    /// <remarks>
    /// A file only, as it always was: a folder stays.
    /// </remarks>
    private async ValueTask DeleteAsync(Bound bound, string name, CancellationToken cancellation)
    {
        var path = Resolve(name);

        if (await bound.Files.FindAsync(scope, path, cancellation) is { Folder: false })
        {
            await bound.Files.DeleteAsync(scope, path, cancellation);

            bound.Vault.Changed(scope.LambdaId, scope.FeatureId);
        }
    }

    private async ValueTask<string[]> ListAsync(Bound bound, CancellationToken cancellation)
        => [.. (await bound.Files.ListAsync(scope, cancellation)).Where(e => !e.Folder).Select(e => e.Path)];

    private async ValueTask<string[]> FoldersAsync(Bound bound, CancellationToken cancellation)
        => [.. (await bound.Files.ListAsync(scope, cancellation)).Where(e => e.Folder).Select(e => e.Path)];

    private async ValueTask CreateFolderAsync(Bound bound, string name, CancellationToken cancellation)
    {
        var path = Resolve(name);

        if (await bound.Files.FindAsync(scope, path, cancellation) is { Folder: true })
        {
            return;
        }

        var entries = await bound.Files.ListAsync(scope, cancellation);

        var allowed = await bound.Room(cancellation);

        if (WorkspacePaths.Measure(entries) + await bound.Beside(cancellation) + (WorkspacePaths.Missing(path, WorkspacePaths.Folders(entries)) + 1) * WorkspaceLimits.Block > allowed)
        {
            throw Full(allowed);
        }

        await bound.Files.CreateFolderAsync(scope, path, cancellation);

        bound.Vault.Changed(scope.LambdaId, scope.FeatureId);
    }

    /// <remarks>
    /// The folder is looked for first, so a name that is not there is said
    /// as the lambda starts rather than as nothing served.
    /// </remarks>
    private async ValueTask<IResourceTree> TreeAsync(Bound bound, string? folder, CancellationToken cancellation)
    {
        if (folder == null)
        {
            return bound.Files.Tree(scope, null);
        }

        var path = Resolve(folder);

        if (await bound.Files.FindAsync(scope, path, cancellation) is not { Folder: true })
        {
            var had = await FoldersAsync(bound, cancellation);

            var known = had.Length > 0
                      ? "The folders this workspace holds are: " + string.Join(", ", had) + "."
                      : "This workspace holds no folders yet.";

            throw new InvalidOperationException($"There is no folder called '{folder}' in the workspace. {known}");
        }

        return bound.Files.Tree(scope, path);
    }

    #endregion

    #region Helpers

    private static string Resolve(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("The name of a workspace file must not be empty.", nameof(name));
        }

        return WorkspacePaths.Resolve(name) ?? throw new UnauthorizedAccessException($"'{name}' is outside of the workspace of this lambda.");
    }

    /// <summary>
    /// Makes sure what is about to be written fits, the folders it goes into
    /// that are not there yet included.
    /// </summary>
    private async ValueTask ReserveAsync(Bound bound, string path, long size, CancellationToken cancellation)
    {
        var entries = await bound.Files.ListAsync(scope, cancellation);

        var added = WorkspaceLimits.Footprint(size) + WorkspacePaths.Missing(path, WorkspacePaths.Folders(entries)) * WorkspaceLimits.Block;

        // a file being replaced is not counted a second time
        var replaced = entries.FirstOrDefault(e => !e.Folder && e.Path == path) is { } existing ? WorkspaceLimits.Footprint(existing.Length) : 0;

        if (added > replaced)
        {
            var allowed = await bound.Room(cancellation);

            if (WorkspacePaths.Measure(entries) + await bound.Beside(cancellation) - replaced + added > allowed)
            {
                throw Full(allowed);
            }
        }
    }

    private static InvalidOperationException Full(long allowed)
        => new($"The data of this lambda - its workspace and its database together - must not take more than {allowed} bytes.");

    #endregion

}
