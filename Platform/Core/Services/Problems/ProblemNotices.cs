using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Deployment.Model;
using GenHTTP.Lambda.Services.Problems.Model;

namespace GenHTTP.Lambda.Services.Problems;

/// <summary>
/// What is noticed of each kind of problem, in the words the operator reads
/// and bounded where it comes from elsewhere.
/// </summary>
/// <remarks>
/// A message is the exception's or the compiler's, which may quote what the
/// code named - never the code itself. Each is cut so that a problem stays
/// small whatever it was handed: the answers that carry it are bounded.
/// </remarks>
public static class ProblemNotices
{

    /// <summary>
    /// How many diagnostics of a build a problem keeps, errors first.
    /// </summary>
    public const int MostDiagnostics = 50;

    /// <summary>
    /// How long a message may be, in characters.
    /// </summary>
    public const int MostMessage = 1000;

    /// <summary>
    /// How long a diagnostic's message may be, in characters.
    /// </summary>
    public const int MostDiagnostic = 500;

    /// <summary>
    /// How long the line saying what went wrong may be, in characters.
    /// </summary>
    public const int MostSummary = 240;

    #region Kinds

    /// <summary>
    /// The version a lambda has online did not build, or did not start: what
    /// the compiler and the platform's checks said, every error of it.
    /// </summary>
    public static ProblemNotice Build(long lambdaId, int version, IReadOnlyList<CompilationDiagnostic> diagnostics)
    {
        var ordered = diagnostics.OrderBy(d => d.Severity == "Error" ? 0 : 1).ToList();

        var kept = ordered.Take(MostDiagnostics)
                          .Select(d => new ProblemDiagnostic(d.Severity, d.Id, Cut(d.Message, MostDiagnostic) ?? "", Cut(d.File, 200), d.Line, d.Column))
                          .ToList();

        var first = ordered.FirstOrDefault()?.Message ?? "nothing was said why";

        var errors = diagnostics.Count(d => d.Severity == "Error");

        return new ProblemNotice(ProblemKind.LambdaBuild, ProblemSubjects.Build(lambdaId, version),
                                 Summary($"Version {version} does not build: {first}"),
                                 new ProblemDetails(null, errors > 1 ? $"{errors} errors" : null, kept, ordered.Count - kept.Count),
                                 LambdaId: lambdaId, Version: version);
    }

    /// <summary>
    /// A demo could not be prepared as the server started.
    /// </summary>
    public static ProblemNotice Demo(string id, string message)
        => new(ProblemKind.DemoPreparation, ProblemSubjects.Demo(id),
               Summary($"The demo {id} could not be prepared: {message}"),
               new ProblemDetails(id, Cut(message, MostMessage), []));

    /// <summary>
    /// A job of the platform failed again, after failing in a row before.
    /// </summary>
    public static ProblemNotice Job(string name, int inARow, Exception failure)
        => new(ProblemKind.JobFailing, ProblemSubjects.Job(name),
               Summary($"The job {name} failed {inARow} times in a row: {failure.Message}"),
               new ProblemDetails(name, Cut($"{failure.GetType().Name}: {failure.Message}", MostMessage), []));

    /// <summary>
    /// The usage report did not arrive.
    /// </summary>
    public static ProblemNotice UsageReport(string failure)
        => new(ProblemKind.UsageReport, ProblemSubjects.UsageReport,
               Summary($"The usage report did not arrive: {failure}"),
               new ProblemDetails(null, Cut(failure, MostMessage), []));

    /// <summary>
    /// A secret of a lambda could not be opened as it read it - sealed with
    /// another key than the server has, as a rule.
    /// </summary>
    /// <param name="name">The name of the secret, never its value</param>
    /// <remarks>
    /// The summary is the platform's: the integration's message, in its own
    /// words, names the secret too and goes into the details alone.
    /// </remarks>
    public static ProblemNotice Secret(long lambdaId, string name, string message)
        => new(ProblemKind.SecretsUnreadable, ProblemSubjects.Secrets,
               Summary($"The secret {name} could not be opened with the key of this server"),
               new ProblemDetails(name, Cut(message, MostMessage), []),
               LambdaId: lambdaId);

    /// <summary>
    /// What a capability kept for a lambda is still there after the lambda was
    /// deleted, and nothing will ask to remove it again.
    /// </summary>
    public static ProblemNotice LambdaData(string capability, long lambdaId, string publicKey, string message)
        => new(ProblemKind.OrphanedData, ProblemSubjects.LambdaData(capability, lambdaId),
               Summary($"What the capability {capability} kept for the deleted lambda {publicKey} could not be removed: {message}"),
               new ProblemDetails(capability, Cut(message, MostMessage), []),
               LambdaKey: publicKey);

    /// <summary>
    /// What a capability kept for a draft is still there after the draft was
    /// merged or deleted, and nothing will ask to remove it again.
    /// </summary>
    public static ProblemNotice DraftData(string capability, long lambdaId, long featureId, string message)
        => new(ProblemKind.OrphanedData, ProblemSubjects.DraftData(capability, lambdaId, featureId),
               Summary($"What the capability {capability} kept for a draft that ended could not be removed: {message}"),
               new ProblemDetails(capability, Cut(message, MostMessage), []),
               LambdaId: lambdaId);

    #endregion

    #region Helpers

    private static string Summary(string line) => Cut(Flat(line), MostSummary)!;

    /// <summary>
    /// A line of what may span several, which a summary is not.
    /// </summary>
    private static string Flat(string text) => string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    internal static string? Cut(string? text, int most)
        => text is { Length: > 0 } && text.Length > most ? text[..(most - 1)] + "…" : text;

    #endregion

}
