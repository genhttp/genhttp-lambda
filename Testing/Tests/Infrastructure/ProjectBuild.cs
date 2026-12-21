using System.Diagnostics;
using System.Text.RegularExpressions;

namespace GenHTTP.Lambda.Tests.Infrastructure;

/// <summary>
/// Builds a project the platform wrote - an export, a clone, a published
/// source - as its owner would, with the .NET SDK, from the directory it is in.
/// </summary>
/// <remarks>
/// What dotnet says is kept whole, warnings included: a project the platform
/// writes builds without a warning of the compiler's, since an agent working
/// in a clone does what a warning asks - and the platform's own files are no
/// part of what it may change. What the compiler warns about is read off the
/// output rather than turned into errors: NuGet's audit warns about the
/// packages of the day, which is no part of what the project is.
/// </remarks>
internal static class ProjectBuild
{
    private static readonly Regex CompilerWarning = new(@"[^\r\n]*: warning CS\d+:[^\r\n]*", RegexOptions.Compiled);

    #region Functionality

    /// <summary>
    /// Builds the project in a directory.
    /// </summary>
    /// <param name="what">What is built, for the messages of the test</param>
    /// <returns>What it was, how dotnet ended and what it said</returns>
    internal static async Task<(string What, int Exit, string Output)> RunAsync(string what, string directory)
    {
        var start = new ProcessStartInfo("dotnet", "build -c Release -nologo")
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        // the machine may speak another language, and the messages are read
        start.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";

        using var process = Process.Start(start)!;

        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();

        await process.WaitForExitAsync();

        return (what, process.ExitCode, await output + await error);
    }

    /// <summary>
    /// Every warning of the compiler's in what a build said, once each.
    /// </summary>
    internal static IReadOnlyList<string> Warnings(string output)
        => [.. CompilerWarning.Matches(output).Select(m => m.Value.Trim()).Distinct(StringComparer.Ordinal)];

    #endregion

}
