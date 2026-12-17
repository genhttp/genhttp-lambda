using GenHTTP.Api.Content.Documentation;

using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Problems.Model;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("Something that keeps going wrong on the installation, as every server of it saw it.")]
public sealed record AdminProblem(
    [Summary("Its number, which names it in `GET /admin/problems/{id}`")]
    long Id,
    [Summary("What it is about: `lambda-build` (the version a lambda has online does not build or start), `demo` (a demo could not be prepared), `job` (a job of the platform failed several times in a row), `usage-report` (the usage report did not arrive), `secrets` (a secret could not be opened with the key of the server) or `orphaned-data` (the data of a deleted lambda or draft could not be removed)")]
    string Kind,
    [Summary("`open` (waits for the operator), `dismissed` (silenced for as long as its cause lasts) or `resolved` (over, and kept as it was closed)")]
    string State,
    [Summary("The lambda it is about, where it is about one")]
    AdminProblemLambda? Lambda,
    [Summary("What went wrong, in a line")]
    string Summary,
    [Summary("When a server first saw it")]
    DateTime FirstSeen,
    [Summary("When a server last saw it")]
    DateTime LastSeen,
    [Summary("How often a server saw it: a build that failed, a job that failed in a row, a report that did not arrive")]
    long Occurrences,
    [Summary("What was last seen of it; only where one problem is read, not in a list")]
    AdminProblemDetails? Details,
    [Summary("What only the operator is shown: which servers and releases saw it, and what became of it")]
    AdminProblemTrail Trail
)
{

    public static AdminProblem Of(Problem problem, bool detailed = false)
        => new(problem.Id,
               ProblemKindNames.Name(problem.Kind),
               ProblemStateNames.Name(problem.State),
               problem.Lambda is { } lambda ? new AdminProblemLambda(lambda.PublicKey, lambda.Version, lambda.Id == null) : null,
               problem.Summary,
               problem.FirstSeen,
               problem.LastSeen,
               problem.Occurrences,
               detailed ? new AdminProblemDetails(problem.Details.Name, problem.Details.Message, problem.Details.Diagnostics, problem.Details.Omitted) : null,
               new AdminProblemTrail(problem.Trail.Nodes, problem.Trail.Releases, problem.Trail.NewestRelease,
                                     problem.Trail.Dismissed, problem.Trail.DismissedNote,
                                     problem.Trail.Resolved, ProblemResolutionNames.Name(problem.Trail.Resolution), problem.Trail.ResolvedNote));

}
