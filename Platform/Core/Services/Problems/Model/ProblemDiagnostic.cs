using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Services.Problems.Model;

/// <summary>
/// One thing a build said, as a problem keeps it: what the compiler or the
/// platform's checks said, and where - never the code it is about.
/// </summary>
[Summary("One thing a build said, as a problem keeps it - never the code it is about.")]
public sealed record ProblemDiagnostic(
    [Summary("`Error` or `Warning`")]
    string Severity,
    [Summary("What kind of message it is: the C# compiler's (`CS0103`), or the platform's (`LAMBDA0004` for a capability the lambda may not use, `LAMBDA` for anything else)")]
    string Id,
    [Summary("What it said, cut after 500 characters")]
    string Message,
    [Summary("The file of the version it is in; absent where it is about none")]
    string? File,
    [Summary("The line, counting from 1; 0 where it is about none")]
    int Line,
    [Summary("The column, counting from 1; 0 where it is about none")]
    int Column
);
