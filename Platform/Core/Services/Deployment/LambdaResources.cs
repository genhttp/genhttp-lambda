using GenHTTP.Api.Content.IO;

using GenHTTP.Lambda.Capabilities;

using GenHTTP.Modules.Files;
using GenHTTP.Modules.Files.Multi;
using GenHTTP.Modules.IO;
using GenHTTP.Modules.SinglePageApplications;
using GenHTTP.Modules.SinglePageApplications.Provider;
using GenHTTP.Modules.StaticWebsites;
using GenHTTP.Modules.StaticWebsites.Provider;

namespace GenHTTP.Lambda.Services.Deployment;

/// <summary>
/// The resources a lambda shipped, as its running code reads them back:
/// <c>Resources</c> in its code.
/// </summary>
/// <remarks>
/// Read from the directory a deployment writes the resources of the version
/// going online to, before it builds the handler - so what the code reads is
/// what it was saved with. It is the other half of the workspace: this is
/// what came with the code, that is what the code has written since.
///
/// Holds nothing of the platform's but where the directory is, so there is
/// nothing to let go of once the platform is gone.
/// </remarks>
internal sealed class LambdaResources : ILambdaResources
{
    private readonly string _root;

    internal LambdaResources(string root)
    {
        _root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;

        Directory.CreateDirectory(_root);
    }

    #region Functionality

    public string Root => _root;

    public bool Exists(string name) => File.Exists(Resolve(name));

    public byte[] ReadBytes(string name) => File.ReadAllBytes(Resolve(name));

    public string ReadText(string name) => File.ReadAllText(Resolve(name));

    public string[] List() => Directory.Exists(_root) ? Relative(Directory.GetFiles(_root, "*", SearchOption.AllDirectories)) : [];

    public string[] Folders() => Directory.Exists(_root) ? Relative(Directory.GetDirectories(_root, "*", SearchOption.AllDirectories)) : [];

    public IResourceTree Tree() => ResourceTree.FromDirectory(_root).Build();

    public IResourceTree Tree(string folder) => ResourceTree.FromDirectory(Folder(folder)).Build();

    /// <remarks>
    /// Served from the directory rather than through a tree, which on the
    /// ioxide engine is its own file handler: descriptors opened once and
    /// read off the ring. The resources of a build do not change while it is
    /// served - a deployment writes them before it builds the handler - so
    /// the directory is never walked again to see whether they did.
    /// </remarks>
    public FileAssetsBuilder Files() => Assets.From(_root).RefreshInterval(Timeout.InfiniteTimeSpan);

    public FileAssetsBuilder Files(string folder) => Assets.From(Folder(folder)).RefreshInterval(Timeout.InfiniteTimeSpan);

    /// <remarks>
    /// From the directory, as <see cref="Files()"/>, so the files are served
    /// by the same handler. GenHTTP's website takes no refresh interval, so
    /// it looks at the directory again at most four times a second while it
    /// is asked for, and finds it unchanged.
    /// </remarks>
    public StaticWebsiteBuilder Website() => StaticWebsite.From(new DirectoryInfo(_root));

    public StaticWebsiteBuilder Website(string folder) => StaticWebsite.From(new DirectoryInfo(Folder(folder)));

    /// <remarks>
    /// From the directory, as <see cref="Website()"/>, with the same
    /// look at it.
    /// </remarks>
    public SinglePageBuilder App() => SinglePageApplication.From(new DirectoryInfo(_root)).ServerSideRouting();

    public SinglePageBuilder App(string folder) => SinglePageApplication.From(new DirectoryInfo(Folder(folder))).ServerSideRouting();

    #endregion

    #region Helpers

    private string Folder(string name)
    {
        var resolved = Resolve(name);

        if (!Directory.Exists(resolved))
        {
            var had = Folders();

            var known = had.Length > 0
                      ? "The folders this lambda ships are: " + string.Join(", ", had) + "."
                      : "This lambda ships no folders - a resource has to be named like 'resources/site/index.html' to be in one.";

            throw new InvalidOperationException($"There is no folder called '{name}' in the resources. {known}");
        }

        return resolved;
    }

    private string Resolve(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("The name of a resource must not be empty.", nameof(name));
        }

        var resolved = Path.GetFullPath(Path.Combine(_root, name));

        if (!resolved.StartsWith(_root, StringComparison.Ordinal))
        {
            throw new ArgumentException("A resource must be inside the directory of the resources.", nameof(name));
        }

        return resolved;
    }

    private string[] Relative(string[] paths) => [.. paths.Select(p => p[_root.Length..].Replace('\\', '/'))];

    #endregion

}
