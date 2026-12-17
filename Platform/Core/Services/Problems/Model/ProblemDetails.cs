namespace GenHTTP.Lambda.Services.Problems.Model;

/// <summary>
/// What was last seen of a problem: what it is about by name, what was said,
/// and the diagnostics of a build - each bounded.
/// </summary>
/// <param name="Name">What within its kind it is about, by the name the operator knows it by: a demo, a job, a capability</param>
/// <param name="Message">What was said of it - the exception's message, as a rule</param>
/// <param name="Diagnostics">What a build said, errors first, as many as are kept</param>
/// <param name="Omitted">How many diagnostics there were beyond those kept</param>
public sealed record ProblemDetails(string? Name, string? Message, IReadOnlyList<ProblemDiagnostic> Diagnostics, int Omitted = 0)
{

    public static ProblemDetails None { get; } = new(null, null, []);

}
