using GenHTTP.Api.Content.Documentation;

using GenHTTP.Lambda.Services.Agents;

namespace GenHTTP.Lambda.Rest.Model;

/// <param name="Offer">
/// What the agent system runs a value as is not said: the pages name what a
/// run went by, which is all they do with it - the operator chooses.
/// </param>
[Summary("Whether this installation builds things, how often it lets one caller, on which options and with which files.")]
public sealed record BuildAvailability(
    [Summary("Whether builds can be asked for: there is an agent, and the operator has not switched building off")]
    bool Available,
    [Summary("How many builds and changes one address may ask for in a day")]
    int PerDay,
    [Summary("The options every run goes by, with their labels and the operator's defaults, the files a message may come with and what the agent does")]
    AgentOffer Offer
);
