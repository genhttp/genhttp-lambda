using GenHTTP.Lambda.Services.Agents;

namespace GenHTTP.Lambda.Mcp;

/// <summary>
/// What a call of one of the operator's tools is, as a step of the run that
/// made it.
/// </summary>
internal static class OperatorSteps
{

    /// <param name="tool">The tool, as an agent calls it</param>
    /// <param name="lambda">The lambda the call names, by its public key</param>
    /// <param name="about">What else the call is about, in a word: a tier, a capability, the name of a file, the number of a problem</param>
    /// <param name="version">The version the call names</param>
    /// <param name="file">The file the call names</param>
    public static AgentStep Of(string tool, string? lambda = null, string? about = null, int? version = null, string? file = null)
        => new(0, "operator", Tool: tool, Lambda: Tidy(lambda), Data: Tidy(about), Version: version, Files: file != null ? [RunSteps.Clip(file, 200)] : null);

    private static string? Tidy(string? text) => string.IsNullOrWhiteSpace(text) ? null : RunSteps.Clip(text.Trim(), 128);

}
