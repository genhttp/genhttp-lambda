using System.IO;
using System.Text;

using GenHTTP.Api.Content.IO;

using GenHTTP.Modules.Files.Multi;
using GenHTTP.Modules.SinglePageApplications.Provider;
using GenHTTP.Modules.StaticWebsites.Provider;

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

    /// <summary>
    /// The resources as a resource tree, to read through GenHTTP's
    /// resources - serving them goes through <see cref="Website()"/>,
    /// <see cref="App()"/> or <see cref="Files()"/>.
    /// </summary>
    IResourceTree Tree();

    /// <summary>One folder of the resources as a resource tree.</summary>
    IResourceTree Tree(string folder);

    /// <summary>
    /// Serves the resources as files, from their directory: a request for a
    /// file is answered with it, any other with nothing.
    /// </summary>
    /// <remarks>
    /// What <see cref="Website()"/> and <see cref="App()"/> serve their files
    /// with too. On the io_uring engine a directory is served natively: every
    /// file opened once and written to the connection by the engine, never
    /// read into memory by the code - which a tree cannot be.
    /// </remarks>
    FileAssetsBuilder Files();

    /// <summary>
    /// Serves one folder of the resources as files, from its directory -
    /// <c>Resources.Files("media")</c> serves resources/media/.
    /// </summary>
    FileAssetsBuilder Files(string folder);

    /// <summary>
    /// Serves the resources as a website, from their directory: a file is
    /// answered with itself, and a folder with its index.html.
    /// </summary>
    /// <remarks>
    /// The whole of resources/, migrations included where the lambda ships
    /// them - <see cref="Website(string)"/> serves only the folder the pages
    /// are in.
    /// </remarks>
    StaticWebsiteBuilder Website();

    /// <summary>
    /// Serves one folder of the resources as a website, from its directory -
    /// <c>Resources.Website("web")</c> serves resources/web/, its index.html
    /// at the root.
    /// </summary>
    /// <remarks>
    /// For pages that link to one another. Served the way
    /// <see cref="Files(string)"/> serves a folder, the fastest way there is.
    /// </remarks>
    StaticWebsiteBuilder Website(string folder);

    /// <summary>
    /// Serves the resources as a single page application, from their
    /// directory: index.html is the shell, and a path that matches no file is
    /// answered with it.
    /// </summary>
    /// <remarks>
    /// A path that names a file (<c>/logo.png</c>) or is below
    /// <c>/.well-known/</c> is not found where there is none, rather than
    /// answered with the page. An app whose routes may end so
    /// (<c>/users/john.doe</c>) adds <c>ServerSideRouting(ignoreFiles: false)</c>.
    /// </remarks>
    SinglePageBuilder App();

    /// <summary>
    /// Serves one folder of the resources as a single page application, from
    /// its directory - <c>Resources.App("web")</c> serves resources/web/.
    /// </summary>
    /// <remarks>
    /// So that a front end can be a folder of files added the same way every
    /// other file is, and served by naming it, rather than having to be the
    /// whole of what the lambda ships. Served the way <see cref="Files(string)"/>
    /// serves a folder, the fastest way there is.
    /// </remarks>
    SinglePageBuilder App(string folder);

    /// <summary>
    /// UTF-8, a byte order mark honoured, as reading a text file does.
    /// </summary>
    private static string Text(byte[] bytes)
    {
        using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, true);

        return reader.ReadToEnd();
    }

}
