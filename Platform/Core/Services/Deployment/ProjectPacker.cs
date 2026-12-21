using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Text;

using GenHTTP.Api.Content;
using GenHTTP.Lambda.Infrastructure;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Deployment.Compilation;
using GenHTTP.Lambda.Services.Deployment.Model;
using GenHTTP.Lambda.Services.Source;

namespace GenHTTP.Lambda.Services.Deployment;

/// <summary>
/// Packs a lambda into a .NET project somebody can open and run.
/// </summary>
/// <remarks>
/// The point of this is to be a way out rather than a way in: the code belongs
/// to whoever wrote it, and a lambda that cannot be taken somewhere else is a
/// lambda held hostage by the convenience of not having to.
///
/// What comes out is as small as a GenHTTP project can be. Program.cs hosts
/// what Project.Create() returns, Project.cs is the snippet, the other files
/// are the lambda's own, and everything that stands in for the platform -
/// Workspace, Resources, Secret, Database and the imports a lambda never had
/// to write - sits in a Platform folder of its own, so it is plain which code
/// is theirs.
///
/// The project is laid out as the lambda is: its resources in resources/,
/// copied beside the program when it is built, and the rest of its code
/// where it was - the documentation in docs/, the tests in tests/, and
/// whatever else it was kept with. Every .cs file of the code is compiled, in
/// whichever folder, as on the platform - and nothing among the resources,
/// nor what dotnet writes or the app keeps while it runs.
///
/// A lambda with a database takes it along: what the app kept is written into
/// database/, and the project references SQLite - Entity Framework Core where
/// the code keeps its records with it, and Evolve where the code migrates
/// with it. One without a database references none of them.
///
/// The same project is what a lambda whose owner published its source is read
/// as on /source, and downloaded as from there - without the database, which
/// is data and never published, and with the license it is published under
/// in LICENSE, where every project keeps it.
/// </remarks>
public static class ProjectPacker
{
    /// <summary>
    /// The GenHTTP package that carries every module a lambda may use, with
    /// the internal engine rather than the one this platform runs on.
    /// </summary>
    /// <remarks>
    /// Ioxide needs Linux and io_uring. The internal engine runs wherever .NET
    /// does, which is what a project somebody opens on their own machine needs.
    /// </remarks>
    private const string Package = "GenHTTP.Full";

    /// <summary>
    /// What the project targets.
    /// </summary>
    /// <remarks>
    /// Not what this platform runs on. It runs on a preview, and handing
    /// somebody a project that needs a preview SDK to open is handing them a
    /// second problem. GenHTTP carries a build for this one.
    /// </remarks>
    private const string Framework = "net10.0";

    /// <summary>
    /// The version of GenHTTP this platform compiles lambdas against, so the
    /// project behaves as the lambda did.
    /// </summary>
    private static readonly string FrameworkVersion = GenHttpVersion();

    /// <summary>
    /// The SQLite library the project talks to its database with.
    /// </summary>
    /// <remarks>
    /// The newest release for the framework the project targets, rather than
    /// the one this platform runs, which is a preview.
    /// </remarks>
    internal const string SqlitePackage = "Microsoft.Data.Sqlite";

    internal const string SqliteVersion = "10.0.12";

    /// <summary>
    /// What the project keeps its records with, where the code uses it: Entity
    /// Framework Core on SQLite, from the same release as the library above.
    /// </summary>
    private const string EntityFrameworkPackage = "Microsoft.EntityFrameworkCore.Sqlite";

    /// <summary>
    /// What migrates the database, at the version the platform runs.
    /// </summary>
    private const string EvolvePackage = "Evolve";

    private static readonly string EvolveVersion = typeof(EvolveDb.Evolve).Assembly.GetName().Version is { } evolve
        ? $"{evolve.Major}.{evolve.Minor}.{Math.Max(0, evolve.Build)}"
        : "3.2.0";

    /// <summary>
    /// What a repository of a lambda leaves out of its commits: what dotnet
    /// run writes, and the data, which a clone keeps where it runs - and a
    /// folder called build taken back in.
    /// </summary>
    /// <remarks>
    /// Anchored to the root, so a folder of the same name elsewhere in the
    /// code is kept.
    ///
    /// A folder called build is what many keep out of every repository of
    /// theirs, in a global ignore, taking it for a build's output. In a lambda
    /// it was what its front end or code is built from - the build folder,
    /// which a lambda kept on its own once, became a folder of its code by
    /// that name - and a .gitignore of the repository overrides a global one,
    /// so it says so.
    /// </remarks>
    internal const string RepositoryIgnored = "/bin/\n/obj/\n/workspace/\n/database/\n" + Reincluded;

    private const string Reincluded = "!/build/\n";

    /// <summary>
    /// What the image of a project is built from: what it compiles and
    /// copies, and nothing else - every other file of the code, the data, the
    /// repository, what dotnet wrote.
    /// </summary>
    /// <remarks>
    /// Named rather than left out, so whatever the code holds - a front end's
    /// sources and what a build installed into them among it - never goes
    /// into the image, whatever it is called. The C# is taken in from every
    /// folder, as the project compiles it, and what the project does not
    /// compile is left out again after it: the last line that matches wins.
    /// </remarks>
    private const string ImageOnly = "*\n!**/*.cs\n!*.csproj\n!Platform/\n!resources/\nbin/\nobj/\nworkspace/\ndatabase/\n";

    /// <summary>
    /// Where the project keeps its database, relative to where it runs.
    /// </summary>
    internal const string DatabaseFile = "database/database.db";

    /// <summary>
    /// The files of <c>Platform/Capabilities/</c> every project carries, whatever
    /// its capabilities: what reads the resources, which are no capability, and
    /// what configures Entity Framework on the database.
    /// </summary>
    internal static IReadOnlySet<string> OwnFiles { get; } = new HashSet<string>(["LocalFolder.cs", "LocalResources.cs", "LocalSerializer.cs", "EntityFramework.cs"], StringComparer.OrdinalIgnoreCase);

    #region Functionality

    /// <summary>
    /// Writes the lambda out as a zipped project.
    /// </summary>
    /// <param name="lambda">What is written into the head of Program.cs</param>
    /// <param name="files">Its files, the snippet first</param>
    /// <param name="database">A plain copy of its database, to carry along</param>
    /// <param name="contracts">How the project gets the contracts its code compiles against, as this build of the platform decides unless given</param>
    /// <param name="capabilities">The capabilities installed, of which it carries those its code uses - the platform's own unless given</param>
    public static byte[] Pack(ExportedLambda lambda, IReadOnlyList<VersionFile> files, string? database = null, ProjectContracts? contracts = null,
                              IReadOnlyList<ExportedCapability>? capabilities = null)
    {
        using var buffer = new MemoryStream();

        Pack(lambda, files, buffer, database, contracts, capabilities);

        return buffer.ToArray();
    }

    /// <summary>
    /// Writes the lambda out as the project its published source is read and
    /// downloaded as: its program and what is written about it, with the
    /// license it is published under.
    /// </summary>
    /// <remarks>
    /// Apart from <see cref="Pack(ExportedLambda, IReadOnlyList{VersionFile}, Stream, string?, ProjectContracts?, IReadOnlyList{ExportedCapability}?)" />
    /// on purpose, and without a database to pass: the export is its owner's
    /// and takes the records along, a published source is everybody's and
    /// never holds data - not the database, not the workspace, not a secret's
    /// value. What cannot be handed in cannot be let out by mistake.
    /// </remarks>
    /// <param name="capabilities">The capabilities installed, of which it carries those its code uses - the platform's own unless given</param>
    public static void Publish(ExportedLambda lambda, IReadOnlyList<VersionFile> files, Stream target, IReadOnlyList<ExportedCapability>? capabilities = null)
    {
        if (lambda.License == null)
        {
            throw new ArgumentException("A published source is packed with the license it is published under.", nameof(lambda));
        }

        Pack(lambda, files, target, database: null, capabilities: capabilities);
    }

    /// <summary>
    /// Writes the lambda out as a zipped project, into the given stream as it
    /// goes - so a database of a gigabyte is streamed, not held, and so is
    /// every file, from where it is kept.
    /// </summary>
    /// <param name="database">A plain copy of its database, to carry along - its owner's export only, see <see cref="Publish" /></param>
    /// <param name="contracts">How the project gets the contracts its code compiles against, as this build of the platform decides unless given</param>
    /// <param name="capabilities">The capabilities installed, of which it carries those its code uses - the platform's own unless given</param>
    public static void Pack(ExportedLambda lambda, IReadOnlyList<VersionFile> files, Stream target, string? database = null, ProjectContracts? contracts = null,
                            IReadOnlyList<ExportedCapability>? capabilities = null)
    {
        contracts ??= ProjectContracts.OfThisBuild;

        var name = Identifier(lambda.PublicKey);

        var code = LambdaSource.Compiled(files);

        var snippet = code.FirstOrDefault(f => f.Name == LambdaSource.EntryName)?.Code ?? string.Empty;

        var awaits = ProjectSnippet.Awaits(snippet);

        var resources = files.Where(f => f.IsResource).ToList();

        // the folders at the top of the code, which its comment names where the platform knows what they hold
        var folders = files.Where(f => f.IsCode && f.Name.Contains('/')).Select(f => f.Name[..f.Name.IndexOf('/')]).Distinct().Order(StringComparer.Ordinal).ToList();

        // only what its code uses of the capabilities, and the database
        // where its copy is carried along
        var names = CodeNames.Of([.. code.Select(f => f.Code)]);

        var exported = (capabilities ?? ExportedCapability.BuiltIn).Where(c => c.IsUsedBy(names) || (c.Id == CapabilityIds.Database && database != null))
                                                                .ToList();

        // what the code talks to its database with, and whether it migrates it
        var data = exported.Any(c => c.Id == CapabilityIds.Database);

        var evolve = data && code.Any(f => f.Code.Contains("Evolve", StringComparison.Ordinal));

        // a context of its own is how code uses Entity Framework
        var entities = data && code.Any(f => f.Code.Contains("DbContext", StringComparison.Ordinal));

        using (var archive = new ZipArchive(target, ZipArchiveMode.Create, true))
        {
            Write(archive, $"{name}/{name}.csproj", Csproj(resources.Count > 0, exported, entities, evolve, contracts));
            Write(archive, $"{name}/Program.cs", Program(lambda, name, awaits, folders, data ? database != null : null));
            Write(archive, $"{name}/{ProjectPaths.Snippet}", ProjectSnippet.ForExport(snippet));

            // the rest as the lambda has it: resources keep their folders,
            // because the code that serves them names those folders
            foreach (var file in files.Where(f => f.Name != LambdaSource.EntryName))
            {
                Write(archive, $"{name}/{ProjectPaths.Of(file.Name)}", file);
            }

            foreach (var (path, content) in StandIns(exported, entities, evolve, contracts))
            {
                Write(archive, $"{name}/{path}", content);
            }

            if (database != null)
            {
                WriteFile(archive, $"{name}/{DatabaseFile}", database);
            }

            if (lambda.License is { } license)
            {
                Write(archive, $"{name}/LICENSE", SourceLicenses.Text(license.License, lambda.Saved.Year, license.Holder));
            }

            // the plain runtime image: since 11.1, GenHTTP.Full no longer brings
            // GenHTTP.Testing, and with it the Kestrel engine and ASP.NET Core
            Write(archive, $"{name}/Dockerfile", Resource("Dockerfile").Replace("{assembly}", name));

            // what the app keeps is kept out of the repository - data is
            // nobody's source - anchored, so a folder of the same name in the
            // code is kept; and a folder called build is the lambda's,
            // whatever a global ignore says of one
            var ignored = data ? "/bin/\n/obj/\n/workspace/\n/database/\n" : "/bin/\n/obj/\n/workspace/\n";

            var tracked = folders.Contains("build") ? $"{ignored}{Reincluded}" : ignored;

            Write(archive, $"{name}/.dockerignore", ImageOnly);
            Write(archive, $"{name}/.gitignore", tracked);
        }
    }

    /// <summary>
    /// The files of the project a lambda's git repository holds: the lambda's
    /// own where <see cref="ProjectPaths"/> puts them, and the platform's around them.
    /// </summary>
    /// <remarks>
    /// The export as a repository needs it. What the platform puts around the
    /// lambda is the same for every commit, whatever the lambda does - only
    /// a newer platform, a new address or a published source change it - so a
    /// push that leaves it alone is right however much it changed, and
    /// somebody who changes it has changed nothing of the lambda. That is why
    /// the project references SQLite, Entity Framework and Evolve whether
    /// the code uses them or not, copies the resources whether there are any
    /// or not, and makes the snippet asynchronous whether it awaits anything
    /// or not: the commit that starts to is somebody's push, and must not need
    /// a project of its own.
    ///
    /// There is no data in it, as in a published source, and nothing that
    /// only the owner may know - the same commits are read by anybody once
    /// the source is published. AGENTS.md tells an agent how to work in it,
    /// and CLAUDE.md points the agent that reads that file instead to it.
    /// </remarks>
    /// <param name="contracts">How the project gets the contracts its code compiles against, as this build of the platform decides unless given</param>
    /// <param name="capabilities">
    /// The capabilities installed, which it carries all - the platform's own unless given: a clone is where an agent writes
    /// code that uses what it did not yet, and a push is what checks whether the lambda may
    /// </param>
    public static IReadOnlyList<ProjectFile> Repository(RepositoryProject project, IReadOnlyList<VersionFile> files, ProjectContracts? contracts = null,
                                                        IReadOnlyList<ExportedCapability>? capabilities = null)
    {
        contracts ??= ProjectContracts.OfThisBuild;

        var exported = capabilities ?? ExportedCapability.BuiltIn;

        var name = Identifier(project.PublicKey);

        var snippet = files.FirstOrDefault(f => f.Name == LambdaSource.EntryName) is { Binary: false } entry ? entry.ReadText() : string.Empty;

        var result = new List<ProjectFile>
        {
            Text($"{name}.csproj", Csproj(true, exported, exported.Any(c => c.Id == CapabilityIds.Database), true, contracts, repository: true)),
            Text(ProjectPaths.Program, RepositoryProgram(project)),
            Text(ProjectPaths.Snippet, ProjectSnippet.ForRepository(snippet), LambdaSource.EntryName)
        };

        // the lambda's own as they are kept, which is what a commit holds
        foreach (var file in files.Where(f => f.Name != LambdaSource.EntryName))
        {
            result.Add(new ProjectFile(ProjectPaths.Of(file.Name), null, file.Name, file));
        }

        foreach (var (path, content) in StandIns(exported, exported.Any(c => c.Id == CapabilityIds.Database), true, contracts))
        {
            result.Add(Text(path, content));
        }

        if (project.License is { } license)
        {
            result.Add(Text("LICENSE", SourceLicenses.Text(license.License, license.Year, license.Holder)));
        }

        result.Add(Text("Dockerfile", Resource("Dockerfile").Replace("{assembly}", name)));

        result.Add(Text(".gitignore", RepositoryIgnored));
        result.Add(Text(".dockerignore", ImageOnly));

        result.Add(Text("AGENTS.md", Resource("Agents.md").Replace("{lambda}", project.PublicKey)
                                                           .Replace("{project}", name)
                                                           .Replace("{address}", project.Address)
                                                           .Replace("{home}", project.Home)
                                                           .Replace("{platform}", project.Installation)));

        result.Add(Text("CLAUDE.md", Resource("Claude.md").Replace("{platform}", project.Installation)));

        return result;
    }

    #endregion

    #region Parts

    /// <summary>
    /// The project file: one package, what it compiles, and the resources
    /// copied beside the program when there are any.
    /// </summary>
    /// <remarks>
    /// It compiles as the platform compiles the lambda: nullable annotations
    /// without their warnings, no implicit usings - Platform/Usings.cs brings
    /// in exactly what the lambda had - and the same warnings kept quiet
    /// (<see cref="BenignWarnings"/>), so what builds here without a warning
    /// compiles there, and an agent is not asked to change what is fine.
    /// Nothing is gathered by default: the project compiles the C# of the
    /// code, in whichever folder, and what stands in for the platform, and
    /// copies its resources. What is not the lambda's is left out by name -
    /// the resources, what dotnet writes, what the app keeps where it runs -
    /// so a .cs file among them is never compiled into the program.
    ///
    /// The project of a repository runs no source generator and no analyzer,
    /// as the platform runs none: code that needs one ([GeneratedRegex])
    /// fails where it is written rather than once pushed. An export is the
    /// way out, a project like any other.
    /// </remarks>
    /// <param name="resources">Whether there are resources to copy</param>
    /// <param name="exported">The capabilities it carries, whose packages it references</param>
    /// <param name="entities">Whether it keeps its records with Entity Framework Core</param>
    /// <param name="evolve">Whether it migrates it with Evolve</param>
    /// <param name="contracts">Whether it references the package of the contracts, or carries their sources</param>
    /// <param name="repository">Whether it is the project of a repository, which is pushed back to the platform</param>
    private static string Csproj(bool resources, IReadOnlyList<ExportedCapability> exported, bool entities, bool evolve, ProjectContracts contracts,
                                 bool repository = false)
    {
        var capabilities = contracts.Version is { } version ? $"\n        <PackageReference Include=\"{ProjectContracts.Package}\" Version=\"{version}\" />" : string.Empty;

        var copy = resources ? "\n        <None Include=\"resources/**\" CopyToOutputDirectory=\"PreserveNewest\" />" : string.Empty;

        var packages = string.Concat(exported.SelectMany(c => c.Export.Packages)
                                             .DistinctBy(p => p.Id, StringComparer.OrdinalIgnoreCase)
                                             .Select(p => $"\n        <PackageReference Include=\"{p.Id}\" Version=\"{p.Version}\" />"));

        var records = entities ? $"\n        <PackageReference Include=\"{EntityFrameworkPackage}\" Version=\"{SqliteVersion}\" />" : string.Empty;

        var migrations = evolve ? $"\n        <PackageReference Include=\"{EvolvePackage}\" Version=\"{EvolveVersion}\" />" : string.Empty;

        var quiet = string.Join(';', BenignWarnings.Ids);

        var generators = repository
            ? """


                <!-- the platform runs no source generator, so neither does a build here -->
                <Target Name="WithoutSourceGenerators" BeforeTargets="CoreCompile">
                    <ItemGroup>
                        <Analyzer Remove="@(Analyzer)" />
                    </ItemGroup>
                </Target>
            """
            : string.Empty;

        return $"""
            <Project Sdk="Microsoft.NET.Sdk">

                <PropertyGroup>
                    <OutputType>Exe</OutputType>
                    <TargetFramework>{Framework}</TargetFramework>
                    <Nullable>annotations</Nullable>
                    <NoWarn>$(NoWarn);{quiet}</NoWarn>
                    <EnableDefaultItems>false</EnableDefaultItems>
                </PropertyGroup>

                <ItemGroup>
                    <PackageReference Include="{Package}" Version="{FrameworkVersion}" />{capabilities}{packages}{records}{migrations}
                </ItemGroup>

                <ItemGroup>
                    <Compile Include="**/*.cs" Exclude="bin/**;obj/**;resources/**;workspace/**;database/**" />{copy}
                </ItemGroup>{generators}

            </Project>

            """;
    }

    /// <summary>
    /// The host, and a word about where the app came from.
    /// </summary>
    /// <param name="folders">The folders at the top of its code, which say what it holds besides the C#</param>
    /// <param name="database">Whether the project carries the app's database; nothing where it has none</param>
    private static string Program(ExportedLambda lambda, string name, bool awaits, IReadOnlyList<string> folders, bool? database)
    {
        var facts = new List<(string Key, string Value)>
        {
            ("Lambda", lambda.Address is { } address ? $"{lambda.PublicKey} ({address})" : lambda.PublicKey),
            ("Version", $"{lambda.Version}, saved {Day(lambda.Saved)}")
        };

        if (!string.IsNullOrWhiteSpace(lambda.Change))
        {
            facts.Add(("Change", OneLine(lambda.Change)));
        }

        if (lambda.License is { } license)
        {
            facts.Add(("License", $"{license.License.Id}, see LICENSE"));

            if (license.Page != null)
            {
                facts.Add(("Source", license.Page));
            }
        }

        // a published source is packed once per version and read by anybody,
        // so it carries nothing that changes from one day to the next
        if (lambda.Exported is { } exported)
        {
            facts.Add(("Exported", Day(exported)));
        }

        facts.Add(("GenHTTP", FrameworkVersion));

        var width = facts.Max(f => f.Key.Length) + 2;

        var header = string.Join("\n", facts.Select(f => $"//   {f.Key.PadRight(width)}{f.Value}"));

        var tag = name.ToLowerInvariant();

        var handler = awaits ? "await Project.CreateAsync()" : "Project.Create()";

        // the names of the secrets, never their values, which stay on the platform
        var secrets = lambda.Secrets?.Order(StringComparer.Ordinal).ToList() ?? [];

        var variables = string.Concat(secrets.Select(s => $" -e {s}"));

        var environment = secrets.Count == 0
            ? string.Empty
            : "\n//\n// Its secrets are environment variables here - set them before it starts; the\n// values stayed on the platform, where nobody can read them back:\n//\n"
            + string.Join("\n", secrets.Select(s => $"//   {s}"));

        var written = (folders.Contains("docs"), folders.Contains("tests")) switch
        {
            (true, true) => "\n//\n// docs/ says what the app is for and why it is built the way it is, and tests/\n// how it is tested - as they were written with it on the platform.",
            (true, false) => "\n//\n// docs/ says what the app is for and why it is built the way it is, as it was\n// written with it on the platform.",
            (false, true) => "\n//\n// tests/ says how it is tested, as it was written with it on the platform.",
            _ => string.Empty
        };

        var mounted = database != null ? " -v \"$PWD/database:/app/database\"" : string.Empty;

        var stored = database switch
        {
            true => $"\n//\n// Its Database is {DatabaseFile}, a SQLite file holding what the app had kept\n// when it was exported.",
            false => $"\n//\n// Its Database is {DatabaseFile}, made empty the first time the app connects.",
            null => string.Empty
        };

        var provided = database != null
            ? "the Workspace\n// the app writes to, the Resources it shipped with (in resources/), the Secret it\n// reads, from environment variables of the same name, and the Database it\n// keeps its records in."
            : "the Workspace\n// the app writes to, the Resources it shipped with (in resources/), and the\n// Secret it reads, from environment variables of the same name.";

        return $"""
            // This app was built as a lambda on GenHTTP Lambda (https://genhttp.dev),
            // where you describe an app - or let your coding agent write it - and it
            // is online at an address of its own a moment later, with every version
            // kept and a way back to each of them.
            //
            {header}
            //
            // It is served by GenHTTP, an embeddable web server for .NET. What it can
            // do, and how: https://genhttp.org/documentation/
            //
            //   dotnet run                    then open http://localhost:8080/
            //
            //   docker build -t {tag} .
            //   docker run -p 8080:8080{variables}{mounted} -v {tag}-data:/app/workspace {tag}
            //
            // Project.cs holds the code of the lambda and the other .cs files here are its
            // own; only those are compiled, as on the platform, and the rest of its files
            // came with it. Platform/ stands in for what the platform provided: {provided}{stored}{environment}{written}

            using GenHTTP.Engine.Internal;
            using GenHTTP.Modules.Practices;

            await Host.Create()
                      .Handler({handler})
                      .Defaults()
                      .RunAsync();

            """;
    }

    /// <summary>
    /// The host of a lambda's repository, and a word about where it is.
    /// </summary>
    /// <remarks>
    /// Without anything that changes from one version to the next - the
    /// number, the change, the secrets the code reads - since it is the same
    /// in every commit, including those a push makes.
    /// </remarks>
    private static string RepositoryProgram(RepositoryProject project)
    {
        var name = Identifier(project.PublicKey);

        var tag = name.ToLowerInvariant();

        return $"""
            // This app is a lambda on {project.Installation} ({project.Home}), where you describe
            // an app - or let your coding agent write it - and it is online at an address
            // of its own a moment later, with every version kept and a way back to each.
            //
            //   Lambda   {project.PublicKey} ({project.Address})
            //   GenHTTP  {FrameworkVersion}
            //
            // This repository is the lambda: every commit of main is one of its versions,
            // every other branch a feature being worked on. AGENTS.md says how to work on it.
            //
            // It is served by GenHTTP, an embeddable web server for .NET. What it can do,
            // and how: https://genhttp.org/documentation/
            //
            //   dotnet run                    then open http://localhost:8080/
            //
            //   docker build -t {tag} .
            //   docker run -p 8080:8080 -v {tag}-data:/app/workspace {tag}
            //
            // Project.cs holds the code of the lambda and the other .cs files here are its
            // own; only those are compiled, as on the platform. Every other file is the
            // lambda's too: docs/ says what the app is for and why it is built the way it
            // is, tests/ how it is tested, and the rest is whatever it is kept with.
            // Platform/ stands in for what the platform provides: the Workspace the app
            // writes to (workspace/), the Resources it ships with (resources/), the Secret
            // it reads, from environment variables of the same name, and the Database it
            // keeps its records in (database/database.db, made empty the first time it
            // connects).

            using GenHTTP.Engine.Internal;
            using GenHTTP.Modules.Practices;

            await Host.Create()
                      .Handler(await Project.CreateAsync())
                      .Defaults()
                      .RunAsync();

            """;
    }

    /// <summary>
    /// What stands in for the platform, in <c>Platform/</c>: the imports a
    /// lambda never had to write, what its workspace, resources, secrets and
    /// database are here - and the contracts they are typed by, where the
    /// project does not take them from NuGet.
    /// </summary>
    /// <remarks>
    /// Typed by the same contracts as on the platform, so the code is the
    /// same in both places and only what implements them differs: a folder,
    /// the directory resources/ is copied to, environment variables and a
    /// SQLite file. Those are the project's own, plain C# in
    /// <c>Platform/Capabilities/</c>, for whoever runs it to read and change.
    /// The database and Entity Framework only where the project references
    /// what they need.
    /// </remarks>
    private static IEnumerable<(string Path, string Content)> StandIns(IReadOnlyList<ExportedCapability> exported, bool entities, bool evolve, ProjectContracts contracts)
    {
        const string Root = ProjectPaths.Platform;

        yield return ($"{Root}Usings.cs", Usings(exported, entities, evolve));
        yield return ($"{Root}LambdaEnvironment.cs", EnvironmentOf(exported));
        yield return ($"{Root}Handlers.cs", Resource("Handlers.cs"));

        // resources and serialization are implicit platform capabilities: every lambda has them
        yield return ($"{Root}Capabilities/LocalFolder.cs", Resource("LocalFolder.cs"));
        yield return ($"{Root}Capabilities/LocalResources.cs", Resource("LocalResources.cs"));
        yield return ($"{Root}Capabilities/LocalSerializer.cs", Resource("LocalSerializer.cs"));

        foreach (var file in exported.SelectMany(c => c.Export.Files).DistinctBy(f => f.Path, StringComparer.OrdinalIgnoreCase))
        {
            yield return ($"{Root}Capabilities/{file.Path}", file.Content);
        }

        if (entities)
        {
            yield return ($"{Root}Capabilities/EntityFramework.cs", Resource("EntityFramework.cs"));
        }

        if (contracts.Version == null)
        {
            foreach (var (file, content) in Contracts.Value)
            {
                yield return ($"{Root}Contracts/{file}", content);
            }
        }
    }

    /// <summary>
    /// What the code reaches of what the platform provided, by the names it
    /// had there, and what provides it here.
    /// </summary>
    /// <remarks>
    /// <c>LambdaScope</c> lets every file say Resources and the members of the
    /// capabilities it carries, as it could on the platform - but not Assets,
    /// the old name of the resources: GenHTTP.Modules.Files has a type called
    /// Assets, and a member of the same name imported beside it would make
    /// both ambiguous.
    /// </remarks>
    private static string EnvironmentOf(IReadOnlyList<ExportedCapability> exported)
    {
        var bound = exported.Where(c => c is { Member: not null, TypeName: not null } && c.Export.LocalSetup != null).ToList();

        var members = string.Concat(bound.Select(c => $"""


                /// <summary>{Escape(c.Description)}</summary>
                public static readonly {c.TypeName} {c.Member} = {c.Export.LocalSetup};
            """));

        var scoped = string.Concat(bound.Select(c => $"\n\n    public static {c.TypeName} {c.Member} => LambdaEnvironment.{c.Member};"));

        var named = string.Join(", ", ["Resources", "Serializer", .. bound.Select(c => c.Member!)]);

        return $$"""
            namespace Platform;

            /// <summary>
            /// What the platform provided, here - typed by the contracts the code
            /// compiled against there.
            /// </summary>
            public static class LambdaEnvironment
            {
                /// <summary>What the app shipped with, resources/, copied beside the program when it is built.</summary>
                public static readonly ILambdaResources Resources = new LocalResources(Path.Combine(AppContext.BaseDirectory, "resources"));

                /// <summary>What the resources were called before.</summary>
                public static ILambdaResources Assets => Resources;

                /// <summary>Hardened JSON, XML, YAML and ProtoBuf serialization.</summary>
                public static readonly ILambdaSerialization Serializer = new LocalSerializer();{{members}}
            }

            /// <summary>
            /// Lets every file say {{named}}, as it could on the platform.
            /// </summary>
            public static class LambdaScope
            {
                public static ILambdaResources Resources => LambdaEnvironment.Resources;

                public static ILambdaSerialization Serializer => LambdaEnvironment.Serializer;{{scoped}}
            }

            """;
    }

    /// <summary>
    /// What every lambda may name without a using.
    /// </summary>
    /// <remarks>
    /// The platform puts the same imports at the top of every file it
    /// compiles, which is why the other files of a lambda have none. Global
    /// here, so they compile as they are.
    /// </remarks>
    /// <remarks>
    /// Entity Framework Core and Evolve only where the project references
    /// them, which is where the code uses them - an import of a package that
    /// is not there does not compile - and the namespaces of a capability
    /// where the project carries it. SQLite as the platform imported it where
    /// SQLite kept the lambda's database, since an exported project keeps its
    /// records in a SQLite file whatever kept them there.
    /// </remarks>
    private static string Usings(IReadOnlyList<ExportedCapability> exported, bool entities, bool evolve)
    {
        var builder = new StringBuilder();

        builder.Append("// What the platform imported into every file of the lambda.").Append('\n');
        builder.Append('\n');

        var data = exported.Any(c => c.Id == CapabilityIds.Database);

        foreach (var import in ModuleCatalog.Imports)
        {
            var referenced = import switch
            {
                ModuleCatalog.EvolveImport => evolve,
                ModuleCatalog.EntityFrameworkImport => entities,
                _ => data
            };

            if (ModuleCatalog.IsData(import) && !referenced)
            {
                continue;
            }

            builder.Append($"global using {import};").Append('\n');
        }

        foreach (var import in exported.SelectMany(c => c.Namespaces).Distinct(StringComparer.Ordinal).Where(n => !ModuleCatalog.Imports.Contains(n)))
        {
            builder.Append($"global using {import};").Append('\n');
        }

        builder.Append('\n');
        builder.Append("global using Platform;").Append('\n');
        builder.Append("global using static Platform.LambdaScope;").Append('\n');

        return builder.ToString();
    }

    private static string Escape(string text) => OneLine(text).Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    #endregion

    #region Plumbing

    /// <summary>
    /// The folder the project of a lambda is packed into, which is also the
    /// name of the project.
    /// </summary>
    public static string Folder(string publicKey) => Identifier(publicKey);

    /// <summary>
    /// A name that is legal as both a folder and a project.
    /// </summary>
    private static string Identifier(string publicKey)
    {
        var builder = new StringBuilder();

        foreach (var character in publicKey)
        {
            builder.Append(char.IsAsciiLetterOrDigit(character) || character is '-' or '_' ? character : '-');
        }

        var name = builder.ToString().Trim('-');

        return name.Length == 0 || !char.IsAsciiLetter(name[0]) ? $"lambda-{name}".TrimEnd('-') : name;
    }

    private static string Day(DateTime value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string OneLine(string value) => string.Join(' ', value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    private static string GenHttpVersion()
    {
        var version = typeof(IHandler).Assembly.GetName().Version ?? new Version(11, 0, 0);

        return $"{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}";
    }

    /// <summary>
    /// The sources of the contracts, as the platform was built with them.
    /// </summary>
    private static readonly Lazy<IReadOnlyList<(string File, string Content)>> Contracts = new(ReadContracts);

    private static IReadOnlyList<(string File, string Content)> ReadContracts()
    {
        const string Prefix = "GenHTTP.Lambda.Resources.Contracts.";

        var assembly = Assembly.GetExecutingAssembly();

        return [.. assembly.GetManifestResourceNames()
                           .Where(n => n.StartsWith(Prefix, StringComparison.Ordinal))
                           .Order(StringComparer.Ordinal)
                           .Select(n => (n[Prefix.Length..], Read(assembly, n)))];
    }

    private static string Read(Assembly assembly, string resource)
    {
        using var stream = assembly.GetManifestResourceStream(resource)
                        ?? throw new InvalidOperationException($"The resource '{resource}' is missing from the assembly.");

        using var reader = new StreamReader(stream);

        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }

    private static string Resource(string file) => ExportTemplates.Read(file);

    private static ProjectFile Text(string path, string content, string? name = null) => new(path, Encoding.UTF8.GetBytes(content), name);

    private static void Write(ZipArchive archive, string path, string content)
        => Write(archive, path, Encoding.UTF8.GetBytes(content));

    private static void WriteFile(ZipArchive archive, string path, string file)
    {
        var entry = archive.CreateEntry(path, CompressionLevel.Optimal);

        using var stream = entry.Open();

        using var source = File.OpenRead(file);

        source.CopyTo(stream);
    }

    private static void Write(ZipArchive archive, string path, byte[] content)
    {
        var entry = archive.CreateEntry(path, CompressionLevel.Optimal);

        using var stream = entry.Open();

        stream.Write(content);
    }

    private static void Write(ZipArchive archive, string path, VersionFile file)
    {
        var entry = archive.CreateEntry(path, CompressionLevel.Optimal);

        using var stream = entry.Open();

        using var source = file.OpenRead();

        source.CopyTo(stream);
    }

    #endregion

}
