using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using GenHTTP.Api.Content.IO;

using GenHTTP.Modules.Files;
using GenHTTP.Modules.Files.Multi;
using GenHTTP.Modules.SinglePageApplications;
using GenHTTP.Modules.SinglePageApplications.Provider;

namespace GenHTTP.Lambda.Capabilities;

/// <summary>
/// The files a lambda keeps: what it writes and what its owner uploads,
/// shared by every version of it and untouched by deploying one. Named
/// <c>Workspace</c> in its code.
/// </summary>
/// <remarks>
/// <para>
/// Names are relative to the workspace and use forward slashes
/// (<c>uploads/2025/photo.jpg</c>); one that leads outside of it is refused.
/// Writing a file makes the folders it is in.
/// </para>
/// <para>
/// Await the asynchronous members (<c>await Workspace.ReadTextAsync("notes.txt")</c>):
/// the files may be kept on another machine. The plain ones are what code
/// written before they existed calls, and wait for them.
/// </para>
/// <para>
/// The other half of the resources (<see cref="ILambdaResources"/>): those
/// came with the code and are replaced by every deployment, this is what the
/// code has written since. Records go into the database rather than here.
/// </para>
/// </remarks>
public interface ILambdaWorkspace
{

    #region Awaited

    /// <summary>Whether a file of that name exists.</summary>
    ValueTask<bool> ExistsAsync(string name, CancellationToken cancellation = default);

    /// <summary>Reads a file as bytes. Throws a <see cref="FileNotFoundException"/> if there is none of that name.</summary>
    ValueTask<byte[]> ReadBytesAsync(string name, CancellationToken cancellation = default);

    /// <summary>Reads a file as UTF-8 text. Throws a <see cref="FileNotFoundException"/> if there is none of that name.</summary>
    async ValueTask<string> ReadTextAsync(string name, CancellationToken cancellation = default)
        => Text(await ReadBytesAsync(name, cancellation));

    /// <summary>Writes bytes into a file, replacing it if it exists.</summary>
    ValueTask WriteBytesAsync(string name, byte[] content, CancellationToken cancellation = default);

    /// <summary>Writes UTF-8 text into a file, replacing it if it exists.</summary>
    ValueTask WriteTextAsync(string name, string content, CancellationToken cancellation = default)
        => WriteBytesAsync(name, Bytes(content), cancellation);

    /// <summary>Removes a file, if it exists.</summary>
    ValueTask DeleteAsync(string name, CancellationToken cancellation = default);

    /// <summary>Every file of the workspace, relative to it.</summary>
    ValueTask<string[]> ListAsync(CancellationToken cancellation = default);

    /// <summary>Every folder of the workspace, relative to it.</summary>
    ValueTask<string[]> FoldersAsync(CancellationToken cancellation = default);

    /// <summary>Makes a folder, so files can be written into it.</summary>
    ValueTask CreateFolderAsync(string name, CancellationToken cancellation = default);

    #endregion

    #region Plain

    /// <summary>Whether a file of that name exists, asked with a plain call - prefer <see cref="ExistsAsync"/>.</summary>
    bool Exists(string name);

    /// <summary>Reads a file as bytes, with a plain call - prefer <see cref="ReadBytesAsync"/>.</summary>
    byte[] ReadBytes(string name);

    /// <summary>Reads a file as UTF-8 text, with a plain call - prefer <see cref="ReadTextAsync"/>.</summary>
    string ReadText(string name) => Text(ReadBytes(name));

    /// <summary>Writes bytes into a file, replacing it if it exists, with a plain call - prefer <see cref="WriteBytesAsync"/>.</summary>
    void WriteBytes(string name, byte[] content);

    /// <summary>Writes UTF-8 text into a file, replacing it if it exists, with a plain call - prefer <see cref="WriteTextAsync"/>.</summary>
    void WriteText(string name, string content) => WriteBytes(name, Bytes(content));

    /// <summary>Removes a file, if it exists, with a plain call - prefer <see cref="DeleteAsync"/>.</summary>
    void Delete(string name);

    /// <summary>Every file of the workspace, relative to it, with a plain call - prefer <see cref="ListAsync"/>.</summary>
    string[] List();

    /// <summary>Every folder of the workspace, relative to it, with a plain call - prefer <see cref="FoldersAsync"/>.</summary>
    string[] Folders();

    /// <summary>Makes a folder, with a plain call - prefer <see cref="CreateFolderAsync"/>.</summary>
    void CreateFolder(string name);

    #endregion

    #region Serving

    /// <summary>The workspace as a resource tree, to be served or read through.</summary>
    IResourceTree Tree();

    /// <summary>One folder of the workspace as a resource tree.</summary>
    IResourceTree Tree(string folder);

    /// <summary>A handler that serves the files of the workspace.</summary>
    TreeAssetsBuilder Files() => Assets.From(Tree());

    /// <summary>A handler that serves the files of one folder of the workspace.</summary>
    TreeAssetsBuilder Files(string folder) => Assets.From(Tree(folder));

    /// <summary>
    /// A single page application over the workspace: index.html is the
    /// shell, and a path that matches no file is answered with it - but for one
    /// that names a file, which is missing.
    /// </summary>
    /// <remarks>
    /// The same as <see cref="ILambdaResources.App()"/>, over the other files.
    /// Which a front end belongs in is a real choice: shipped with the code
    /// it is versioned, travels with every copy of the code and is replaced
    /// by every deployment; here it is uploaded once, outlives every
    /// deployment and changes without one. A site that is part of the
    /// program wants the first, a site somebody uploads this one.
    /// </remarks>
    SinglePageBuilder App() => SinglePageApplication.From(Tree()).ServerSideRouting();

    /// <summary>A single page application over one folder of the workspace.</summary>
    SinglePageBuilder App(string folder) => SinglePageApplication.From(Tree(folder)).ServerSideRouting();

    #endregion

    #region Plumbing

    /// <summary>
    /// UTF-8, a byte order mark honoured, as reading a text file does.
    /// </summary>
    private static string Text(byte[] bytes)
    {
        using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, true);

        return reader.ReadToEnd();
    }

    private static byte[] Bytes(string content) => content == null ? [] : Encoding.UTF8.GetBytes(content);

    #endregion

}
