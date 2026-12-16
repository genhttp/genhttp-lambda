using System.IO.Compression;
using System.Text.Json;

using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Deployment;
using GenHTTP.Lambda.Services.Deployment.Model;
using GenHTTP.Lambda.Tests.Infrastructure;

namespace GenHTTP.Lambda.Tests.Compilation;

/// <summary>
/// The lambdas online on an installation, judged by the code guard of this
/// checkout: what a change to the guard would refuse that runs today.
/// </summary>
/// <remarks>
/// A tool for the operator, run before a guard that refuses more is
/// released: inconclusive unless <c>LAMBDA_JUDGE_URL</c> names an
/// installation and <c>LAMBDA_JUDGE_TOKEN</c> holds its admin token, or
/// <c>LAMBDA_JUDGE_DIRS</c> lists clones of lambdas (separated by
/// <c>:</c>), which are judged instead. It
/// pages through every lambda the operator sees, the demos included, reads
/// the version online of each as a project, and compiles it here with every
/// capability granted - so what it reports is what lambdas may not do at
/// all, not what their tier withholds. The report, a lambda per line and
/// every refusal under it, goes to <c>LAMBDA_JUDGE_REPORT</c> or
/// <c>judged.txt</c> in the working directory; nothing is written to the
/// installation.
/// </remarks>
[TestClass]
public sealed class InstalledLambdasTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [TestMethod]
    public async Task WhatRunsOnAnInstallationIsJudgedByThisGuard()
    {
        var url = Environment.GetEnvironmentVariable("LAMBDA_JUDGE_URL");
        var token = Environment.GetEnvironmentVariable("LAMBDA_JUDGE_TOKEN");
        var directories = Environment.GetEnvironmentVariable("LAMBDA_JUDGE_DIRS");

        if ((string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(token)) && string.IsNullOrWhiteSpace(directories))
        {
            Assert.Inconclusive("Set LAMBDA_JUDGE_URL to an installation (https://genhttp.dev) and LAMBDA_JUDGE_TOKEN to its admin token to judge the lambdas online there, or LAMBDA_JUDGE_DIRS to clones of lambdas.");
            return;
        }

        await using var fixture = await LambdaFixture.CreateAsync();

        var everything = fixture.Rules.SettingsFor(LambdaTier.Production);

        foreach (var capability in new[] { CapabilityIds.Connectivity, "database", "workspace", "secrets", CapabilityIds.Agent })
        {
            everything = everything.With(capability);
        }

        var report = new List<string>();

        var (judged, refused, unread) = (0, 0, 0);

        async Task JudgeAsync(string name, Func<Task<IReadOnlyList<LambdaFile>>> read)
        {
            judged++;

            IReadOnlyList<LambdaFile> files;

            try
            {
                files = await read();
            }
            catch (Exception e)
            {
                unread++;

                report.Add($"{name}: not read - {e.Message}");
                return;
            }

            var outcome = await fixture.Deployments.ValidateAsync(VersionFile.FromSent(files), settings: everything);

            if (outcome.Success)
            {
                report.Add($"{name}: accepted");
                return;
            }

            refused++;

            report.Add($"{name}: REFUSED");
            report.AddRange(outcome.Diagnostics.Where(d => d.Severity == "Error").Select(d => $"    {d.Id} {d.File ?? LambdaSource.EntryName}:{d.Line}:{d.Column} {d.Message}"));
        }

        if (!string.IsNullOrWhiteSpace(directories))
        {
            foreach (var directory in directories.Split(':', StringSplitOptions.RemoveEmptyEntries))
            {
                await JudgeAsync(directory, () => ReadAsync(Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                                                                     .Where(f => !f.Contains("/.git/") && !f.Contains("/bin/") && !f.Contains("/obj/") && !f.Contains("/node_modules/"))
                                                                     .Select(f => (Path.GetRelativePath(directory, f), (Func<Stream>)(() => File.OpenRead(f))))));
            }
        }
        else
        {
            using var client = new HttpClient { BaseAddress = new Uri(url!.TrimEnd('/') + "/api/v1/"), Timeout = TimeSpan.FromMinutes(2) };

            client.DefaultRequestHeaders.Add("X-Admin-Token", token);

            for (var page = 1; ; page++)
            {
                var listing = await client.GetFromJsonAsync<Listing>($"admin/lambdas?demos=true&page={page}", Json)
                           ?? throw new InvalidOperationException("The installation sent no listing");

                foreach (var lambda in listing.Lambdas.Where(l => l.ActiveVersion != null))
                {
                    await JudgeAsync($"{lambda.PublicKey} ({lambda.Tier}, version {lambda.ActiveVersion})", () => DownloadAsync(client, lambda.PrivateKey, lambda.ActiveVersion!.Value));
                }

                if (page >= listing.Pages)
                {
                    break;
                }
            }
        }

        report.Insert(0, $"{judged} lambdas online judged, {refused} refused, {unread} not read");

        var path = Environment.GetEnvironmentVariable("LAMBDA_JUDGE_REPORT") ?? Path.GetFullPath("judged.txt");

        await File.WriteAllLinesAsync(path, report);

        Console.WriteLine($"{report[0]} - see {path}");
    }

    /// <summary>
    /// A version as the code guard sees it: lambda.cs taken back out of
    /// Project.cs, and every other file of the lambda's own as it is.
    /// </summary>
    private static async Task<IReadOnlyList<LambdaFile>> DownloadAsync(HttpClient client, string privateKey, int version)
    {
        await using var stream = await client.GetStreamAsync($"lambdas/{privateKey}/versions/{version}/zip?layout=project");

        var buffer = new MemoryStream();

        await stream.CopyToAsync(buffer);

        buffer.Position = 0;

        using var zip = new ZipArchive(buffer, ZipArchiveMode.Read);

        return await ReadAsync(zip.Entries.Where(e => !e.FullName.EndsWith('/')).Select(e => (e.FullName, (Func<Stream>)e.Open)));
    }

    private static async Task<IReadOnlyList<LambdaFile>> ReadAsync(IEnumerable<(string Name, Func<Stream> Open)> entries)
    {
        var files = new List<LambdaFile>();

        foreach (var (entry, open) in entries)
        {
            var name = entry.Replace('\\', '/');

            // what stands in for the platform in a project, and is not the lambda's
            if (!name.EndsWith(".cs", StringComparison.Ordinal) || name is "Program.cs" || name.StartsWith("Platform/", StringComparison.Ordinal))
            {
                continue;
            }

            using var reader = new StreamReader(open());

            var text = await reader.ReadToEndAsync();

            if (name == "Project.cs")
            {
                var unwrapped = ProjectSnippet.Unwrap(text);

                files.Add(new LambdaFile(LambdaSource.EntryName, unwrapped.Snippet ?? throw new InvalidOperationException(unwrapped.Complaint)));
            }
            else if (name.EndsWith(".cs", StringComparison.Ordinal))
            {
                files.Add(new LambdaFile(name, text));
            }
        }

        // lambda.cs first, as the platform keeps it: the compiler is handed
        // the first file as the snippet, and a directory lists in any order
        return [.. files.OrderBy(f => f.Name == LambdaSource.EntryName ? 0 : 1)];
    }

    private sealed record Listing(List<Listed> Lambdas, int Pages);

    private sealed record Listed(string PublicKey, string PrivateKey, string Tier, int? ActiveVersion);

}
