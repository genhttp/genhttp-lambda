using GenHTTP.Lambda.Tests.Infrastructure;

namespace GenHTTP.Lambda.Tests.Git;

/// <summary>
/// A clone is a .NET project that builds where the agent works: what builds
/// there without a warning is what the platform compiles when it is pushed,
/// and what the platform cannot compile does not build there either - or,
/// where a local build cannot tell, is refused on the push, saying why.
/// </summary>
[TestClass]
public sealed class LocalBuildTests
{

    /// <summary>
    /// The code as an agent writes it in a clone, as in any C# project: using
    /// declarations in <c>BuildAsync()</c>, types in namespaces of their own,
    /// file-scoped and in a block, imported where they are used, and nullable
    /// annotations without a directive.
    /// </summary>
    private const string Project = """
        using Shelf.Models;
        using Shelf.Storage;

        public static class Project
        {
            // Workspace, Resources, Secret and Database come from Platform/, for every file

            public static async Task<IHandler> CreateAsync() => Platform.Handlers.From(await BuildAsync());

            private static async Task<object> BuildAsync()
            {
                await using var stream = new MemoryStream();
                using var writer = new StreamWriter(stream);

                await writer.WriteAsync("read from a stream");
                await writer.FlushAsync();

                var greeting = System.Text.Encoding.UTF8.GetString(stream.ToArray());

                string? missing = null;

                return Inline.Create()
                             .Get(() => Shelves.Describe(new Item(missing ?? greeting)));
            }
        }

        """;

    private const string Item = """
        namespace Shelf.Models;

        public record Item(string Name, string? Note = null);

        """;

    private const string Shelves = """
        using Shelf.Models;

        namespace Shelf.Storage
        {
            public static class Shelves
            {
                public static Label Describe(Item item) => new($"{item.Name}{item.Note}");
            }

            public record Label(string Text);
        }

        """;

    [TestMethod]
    public async Task WhatBuildsInACloneIsWhatThePlatformCompiles()
    {
        await using var fixture = await LambdaFixture.CreateAsync();

        using var git = new GitClient();

        await ACloneWrittenAsACSharpProjectBuildsAndGoesOnlineAsWrittenAsync(fixture, git);
        await WhatThePlatformDoesNotCompileIsSaidBeforeItGoesOnlineAsync(fixture, git);
    }

    private static async Task ACloneWrittenAsACSharpProjectBuildsAndGoesOnlineAsWrittenAsync(LambdaFixture fixture, GitClient git)
    {
        var lambda = await fixture.CreateLambdaAsync("written");

        var clone = await git.CloneAsync(fixture.EditorUrl(lambda), "written");

        git.Write("written", "Project.cs", Project);
        git.Write("written", "Models/Item.cs", Item);
        git.Write("written", "Storage/Shelves.cs", Shelves);

        var (_, exit, output) = await ProjectBuild.RunAsync("written", clone);

        Assert.AreEqual(0, exit, $"the clone builds:\n{output}");
        Assert.IsEmpty(ProjectBuild.Warnings(output), $"without a warning to act on - string? needs no #nullable:\n{string.Join("\n", ProjectBuild.Warnings(output))}");

        await git.CommitAsync("written", "Describes what it read");

        var pushed = await git.TryAsync("written", "push", "-o", "deploy");

        Assert.IsTrue(pushed.Success, $"what built there compiles here: {pushed}");
        Assert.Contains("Version 2 is online at", pushed.Said);

        Assert.AreEqual("{\"text\":\"read from a stream\"}", await fixture.CallAsync("http://written.localhost/"), "and runs as it was written");

        var code = (await fixture.VersionAsync(lambda, 2)).Files.Single(f => f.Name == "lambda.cs").Code;

        Assert.Contains("await using var stream = new MemoryStream();", code, "the using declarations stay statements of the lambda");
        Assert.DoesNotContain("public static class Project", code, "and the class around them is the clone's");
    }

    /// <summary>
    /// A source generator does not run on the platform, and a clone builds
    /// without them, so code that needs one fails where it is written; a
    /// global using, or a namespace around Project.cs, builds locally and is
    /// refused on the push for what it is.
    /// </summary>
    private static async Task WhatThePlatformDoesNotCompileIsSaidBeforeItGoesOnlineAsync(LambdaFixture fixture, GitClient git)
    {
        var lambda = await fixture.CreateLambdaAsync("generated");

        var clone = await git.CloneAsync(fixture.EditorUrl(lambda), "generated");

        git.Write("generated", "Patterns.cs", """
            using System.Text.RegularExpressions;

            public static partial class Patterns
            {
                [GeneratedRegex("^[0-9]+$")]
                public static partial Regex Digits();
            }

            """);

        var (_, exit, output) = await ProjectBuild.RunAsync("generated", clone);

        Assert.AreNotEqual(0, exit, $"a method only a source generator implements does not build in the clone either:\n{output}");
        Assert.Contains("error CS8795", output, "for want of its implementation");

        await git.CommitAsync("generated", "Matches digits");

        var refused = await git.TryAsync("generated", "push");

        Assert.IsFalse(refused.Success, "nor does it compile on the platform");
        Assert.Contains("Patterns.cs(6,", refused.Said, "where it is declared");
        Assert.Contains("No source generator runs", refused.Said, "saying why, and what to write instead");

        await git.RunAsync("generated", "reset", "--hard", "origin/main");

        git.Write("generated", "GlobalUsings.cs", "global using System.Text;\n");

        await git.CommitAsync("generated", "Imports text everywhere");

        var global = await git.TryAsync("generated", "push");

        Assert.IsFalse(global.Success, "a global using is not available on the platform");
        Assert.Contains("GlobalUsings.cs(1,1)", global.Said, "where it is written");
        Assert.Contains("'global using' is not available on this platform", global.Said, "saying so, and what to write instead");

        // Project.cs is lambda.cs, whose code is the body of a method
        await git.RunAsync("generated", "reset", "--hard", "origin/main");

        git.Write("generated", "Project.cs", "namespace Shelf;\n\n" + git.Read("generated", "Project.cs"));

        await git.CommitAsync("generated", "Puts the project in a namespace");

        var spaced = await git.TryAsync("generated", "push");

        Assert.IsFalse(spaced.Success, "a namespace around Project.cs is not taken");
        Assert.Contains("Project.cs declares no namespace", spaced.Said, "saying so, and where to declare one");

        Assert.HasCount(1, await fixture.VersionsAsync(lambda), "no version is made of any of them");
    }

}
