using GenHTTP.Lambda.Services.Deployment.Model;
using GenHTTP.Lambda.Tests.Infrastructure;

namespace GenHTTP.Lambda.Tests.Compilation;

/// <summary>
/// What the code of a lambda compiles against - its workspace, resources,
/// secrets, database and the context of Entity Framework on it - member by
/// member, with the types each answers.
/// </summary>
/// <remarks>
/// Written down before the classes generated into every lambda were replaced
/// by contracts of their own, and kept: every lambda an installation keeps was
/// written against these members, and compiles against them as long as there
/// are no stored versions to rewrite. A member that is gone, or answers
/// another type, fails here before it fails somebody's lambda.
/// </remarks>
[TestClass]
public sealed class SurfaceTests
{

    /// <summary>
    /// Every member, named from the top-level code of lambda.cs - where the
    /// old name of the resources, Assets, means them too.
    /// </summary>
    private const string Entry = """
        using Microsoft.Data.Sqlite;

        using GenHTTP.Modules.Files.Multi;
        using GenHTTP.Modules.SinglePageApplications.Provider;
        using GenHTTP.Modules.StaticWebsites.Provider;

        // the workspace, awaited
        bool exists = await Workspace.ExistsAsync("a.txt");
        string text = await Workspace.ReadTextAsync("a.txt");
        byte[] bytes = await Workspace.ReadBytesAsync("a.txt", CancellationToken.None);
        await Workspace.WriteTextAsync("a.txt", "x");
        await Workspace.WriteBytesAsync("a.txt", new byte[0], CancellationToken.None);
        await Workspace.DeleteAsync("a.txt");
        string[] files = await Workspace.ListAsync();
        string[] folders = await Workspace.FoldersAsync();
        await Workspace.CreateFolderAsync("f");

        // the workspace, plain - as code written before the awaited forms calls it
        bool plainExists = Workspace.Exists("a.txt");
        string plainText = Workspace.ReadText("a.txt");
        byte[] plainBytes = Workspace.ReadBytes("a.txt");
        Workspace.WriteText("a.txt", "x");
        Workspace.WriteBytes("a.txt", new byte[0]);
        Workspace.Delete("a.txt");
        string[] plainFiles = Workspace.List();
        string[] plainFolders = Workspace.Folders();
        Workspace.CreateFolder("f");

        // the workspace, served
        IResourceTree tree = Workspace.Tree();
        IResourceTree folderTree = Workspace.Tree("f");
        TreeAssetsBuilder served = Workspace.Files();
        TreeAssetsBuilder servedFolder = Workspace.Files("f");
        SinglePageBuilder app = Workspace.App();
        SinglePageBuilder folderApp = Workspace.App("f");

        // the resources, and their old name
        string root = Resources.Root;
        bool shipped = Resources.Exists("x.txt");
        string shippedText = Resources.ReadText("x.txt");
        byte[] shippedBytes = Resources.ReadBytes("x.txt");
        string[] shippedFiles = Resources.List();
        string[] shippedFolders = Resources.Folders();
        IResourceTree shippedTree = Resources.Tree();
        IResourceTree shippedFolderTree = Resources.Tree("f");
        FileAssetsBuilder shippedServed = Resources.Files();
        FileAssetsBuilder shippedFolderServed = Resources.Files("f");
        SinglePageBuilder shippedApp = Resources.App();
        SinglePageBuilder shippedFolderApp = Resources.App("f");
        StaticWebsiteBuilder shippedSite = Resources.Website();
        StaticWebsiteBuilder shippedFolderSite = Resources.Website("f");
        string old = Assets.ReadText("x.txt");

        // the secrets
        string secret = await Secret.ReadAsync("KEY");
        bool set = await Secret.ExistsAsync("KEY", CancellationToken.None);
        string plainSecret = Secret.Read("KEY");
        bool plainSet = Secret.Exists("KEY");

        // the database: SQLite keeps it here, so code that names its connection compiles
        DbConnection connection = await Database.GetConnectionAsync();
        SqliteConnection sqlite = await Database.GetConnectionAsync(CancellationToken.None);
        SqliteConnection plainSqlite = Database.GetConnection();

        // all of it through the environment, which a type of the author's own of the same name leaves reachable
        var environment = (LambdaEnvironment.Workspace, LambdaEnvironment.Resources, LambdaEnvironment.Assets, LambdaEnvironment.Secret, LambdaEnvironment.Database);

        return Inline.Create().Get(() => Kept.Text());

        class Records : DbContext
        {
            private readonly DbConnection _connection;

            public Records(DbConnection connection) => _connection = connection;

            protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseDatabase(_connection);
        }
        """;

    /// <summary>
    /// The same from a type in a file of its own, where Assets is the Files
    /// module's type and the context is a generic one.
    /// </summary>
    private const string Other = """
        public static class Kept
        {
            public static string Text() => Resources.ReadText("x.txt") + Workspace.ReadText("a.txt") + Secret.Read("KEY");

            public static async Task<string> TextAsync()
            {
                await using var connection = await Database.GetConnectionAsync();

                await using var records = new Typed(new DbContextOptionsBuilder<Typed>().UseDatabase(connection).Options);

                return await Workspace.ReadTextAsync("a.txt") + await Secret.ReadAsync("KEY");
            }
        }

        public class Typed : DbContext
        {
            public Typed(DbContextOptions<Typed> options) : base(options) { }
        }
        """;

    [TestMethod]
    public async Task EveryMemberLambdasWereWrittenAgainstCompilesWithTheTypesItHad()
    {
        await using var fixture = await LambdaFixture.CreateAsync();

        var outcome = await fixture.Deployments.ValidateAsync([VersionFile.FromText(LambdaSource.EntryName, Entry), VersionFile.FromText("Kept.cs", Other)]);

        Assert.IsTrue(outcome.Success, "what lambdas were written against compiles: " + string.Join("; ", outcome.Diagnostics.Select(d => $"{d.File}:{d.Line} {d.Message}")));
    }

}
