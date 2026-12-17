using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("A page of problems, the one seen last first.")]
public sealed record AdminProblemPage(
    [Summary("The problems of this page, at most 20, without their details")]
    IReadOnlyList<AdminProblem> Problems,
    [Summary("How many problems match, across every page")]
    int Matched,
    [Summary("This page, counting from 1")]
    int Page,
    [Summary("How many pages there are")]
    int Pages,
    [Summary("How many there are in each state, of the kind and lambda asked for")]
    AdminProblemCounts Counts
);
