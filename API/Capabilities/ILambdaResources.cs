using System.IO;
using System.Text;

using GenHTTP.Api.Content.IO;

using GenHTTP.Modules.Files.Multi;
using GenHTTP.Modules.SinglePageApplications;
using GenHTTP.Modules.SinglePageApplications.Provider;

namespace GenHTTP.Lambda.Capabilities;

/// <summary>
/// What a lambda shipped with its code, in resources/ - its front end, its
/// migrations, whatever it reads or serves - as it reads them back. Named
/// <c>Resources</c> in its code (and <c>Assets</c>, their name before, in the
/// top-level code of lambda.cs).
/// </summary>
/// <remarks>
/// Read only, and part of the version: every deployment writes those of the
/// version going online, so what the code reads is what it was saved with.
/// What the code writes goes into the workspace (<see cref="ILambdaWorkspace"/>).
/// Names are relative to resources/ and use forward slashes.
/// </remarks>
public interface ILambdaResources
{

    /// <summary>The absolute path the resources were written to.</summary>
    string Root { get; }

    /// <summary>Whether a resource was shipped under this name.</summary>
    bool Exists(string name);

    /// <summary>Reads a resource as bytes.</summary>
    byte[] ReadBytes(string name);

    /// <summary>Reads a resource as UTF-8 text.</summary>
    string ReadText(string name) => Text(ReadBytes(name));

    /// <summary>Every resource that was shipped, relative to resources/.</summary>
    string[] List();

    /// <summary>The folders resources were shipped in, relative to resources/.</summary>
    string[] Folders();

    /// <summary>The resources as a resource tree, ready to be served.</summary>
    IResourceTree Tree();

    /// <summary>One folder of the resources as a resource tree.</summary>
    IResourceTree Tree(string folder);

    /// <summary>A handler that serves the resources as files.</summary>
    FileAssetsBuilder Files();

    /// <summary>A handler that serves one folder of the resources as files.</summary>
    FileAssetsBuilder Files(string folder);

    /// <summary>
    /// A single page application over the resources: index.html is the
    /// shell, and a path that matches no file is answered with it.
    /// </summary>
    SinglePageBuilder App() => SinglePageApplication.From(Tree()).ServerSideRouting();

    /// <summary>
    /// A single page application over one folder of the resources -
    /// <c>Resources.App("web")</c> serves resources/web/.
    /// </summary>
    /// <remarks>
    /// So that a front end can be a folder of files added the same way every
    /// other file is, and served by naming it, rather than having to be the
    /// whole of what the lambda ships.
    /// </remarks>
    SinglePageBuilder App(string folder) => SinglePageApplication.From(Tree(folder)).ServerSideRouting();

    /// <summary>
    /// UTF-8, a byte order mark honoured, as reading a text file does.
    /// </summary>
    private static string Text(byte[] bytes)
    {
        using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, true);

        return reader.ReadToEnd();
    }

}
