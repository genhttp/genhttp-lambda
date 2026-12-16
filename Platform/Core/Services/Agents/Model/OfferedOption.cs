using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Services.Agents;

/// <remarks>
/// The options are the agent integration's, so another integration brings
/// others; the platform describes them and their active defaults so pages can
/// label and order what runs wrote.
/// </remarks>
[Summary("An option of the installation's agent - such as the model - with its known values and active default.")]
public sealed record OfferedOption(
    [Summary("What it is called, as the agent integration names it - `model`, `effort`")]
    string Name,
    [Summary("What the pages call it, in English")]
    string Label,
    [Summary("The values the integration knows, in display order")]
    IReadOnlyList<OfferedValue> Values,
    [Summary("The value runs use on this installation")]
    string Default
);
