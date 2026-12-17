using GenHTTP.Api.Content.Documentation;
using GenHTTP.Api.Protocol;

using GenHTTP.Lambda.Infrastructure;
using GenHTTP.Lambda.Rest.Infrastructure;
using GenHTTP.Lambda.Rest.Model;
using GenHTTP.Lambda.Services.Meta;
using GenHTTP.Lambda.Services.Problems;

using GenHTTP.Modules.Reflection;
using GenHTTP.Modules.Webservices;

using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Rest;

/// <summary>
/// The problems of the installation, for the operator to look into, dismiss
/// and resolve.
/// </summary>
[Tag(ApiDocumentation.Administration)]
public sealed class AdminProblemResource(IProblemService problems, ILogger<AdminProblemResource> logger)
{

    [ResourceMethod("problems")]
    [Summary("Lists the problems of the installation")]
    [Remarks("""
             What keeps going wrong and somebody can do something about, as every server of the installation saw it: the version
             a lambda has online that does not build or start, a demo that could not be prepared, a job of the platform failing
             several times in a row, the usage report not arriving, a secret that cannot be opened with the key of the server,
             the data of a deleted lambda or draft that could not be removed. One request that failed is no problem.

             Twenty to a page, the one seen last first, without their details (`GET /admin/problems/{id}`). The same problem seen
             by several servers is one, counted on. An open one waits for the operator; a dismissed one is silenced for as long as
             its cause lasts, and resolved all the same when it goes; a resolved one is kept as it was closed for 30 days, and
             whatever happens again is a problem of its own. What a lambda's build failing is about is the version it has
             online: another version going online, the lambda taken offline, blocked or deleted resolve it.
             """)]
    [Response(ResponseStatus.BadRequest, "There is no such state or kind.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [return: Summary("A page of problems, and how many there are in each state")]
    public async ValueTask<AdminProblemPage> GetProblems([Summary("Only problems in this state: `open`, `dismissed` or `resolved`; absent, or `all`, for every state")] string? state,
                                                         [Summary("Only problems of this kind: `lambda-build`, `demo`, `job`, `usage-report`, `secrets` or `orphaned-data`")] string? kind,
                                                         [Summary("Only problems about the lambda of this public key - kept after it was deleted")] string? lambda,
                                                         [Summary("The page, counting from 1")] int page = 1)
    {
        var wanted = Math.Max(1, page);

        var query = ProblemQueries.Parse(state, kind, lambda);

        var result = await problems.ListAsync(query, wanted - 1);

        var pages = Math.Max(1, (result.Matched + ProblemService.PageSize - 1) / ProblemService.PageSize);

        return new AdminProblemPage([.. result.Problems.Select(p => AdminProblem.Of(p))], result.Matched, Math.Min(wanted, pages), pages,
                                    new AdminProblemCounts(result.Counts.Open, result.Counts.Dismissed, result.Counts.Resolved));
    }

    [ResourceMethod("problems/:id")]
    [Summary("Reads one problem, with what was last seen of it")]
    [Remarks("""
             Everything kept of it: what it is about, when and how often it was seen, what was said - every diagnostic of a build
             that failed, up to 50 - which servers and releases saw it, and who dismissed or resolved it, when and why. Never
             code, a secret's value, a file's content or an editor key.
             """)]
    [Response(ResponseStatus.NotFound, "There is no problem of this number - or it was resolved more than 30 days ago.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [return: Summary("The problem")]
    public async ValueTask<AdminProblem> GetProblem([Summary("The number of the problem")] long id)
        => AdminProblem.Of(await problems.ReadAsync(id) ?? throw LambdaException.NotFound($"There is no problem #{id}."), detailed: true);

    [ResourceMethod(Method.Post, "problems/:id/dismiss")]
    [Summary("Dismisses an open problem")]
    [Remarks("""
             Takes it out of what waits: it is not counted on the dashboard or beside the section anymore. It stays dismissed as
             it happens again, on any server - what is seen of it is still written down - and is resolved all the same where its
             cause goes. If it then happens again it is a new problem, open. Dismissing a dismissed problem changes nothing.
             """)]
    [Response(ResponseStatus.NotFound, "There is no problem of this number.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.Conflict, "The problem is resolved already, and kept as it was closed.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [return: Summary("The problem afterwards")]
    public async ValueTask<AdminProblem> Dismiss([Summary("The number of the problem")] long id, ProblemDecision? body)
    {
        var problem = await problems.DismissAsync(id, body?.Note);

        logger.ProblemDismissed(id);

        return AdminProblem.Of(problem, detailed: true);
    }

    [ResourceMethod(Method.Post, "problems/:id/resolve")]
    [Summary("Resolves an open or dismissed problem")]
    [Remarks("""
             Closes it, as the operator who did something about it - data left of a deleted lambda removed by hand, a key put
             back. It is kept as it was closed for 30 days; whatever happens again is a new problem, open.
             """)]
    [Response(ResponseStatus.NotFound, "There is no problem of this number.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.Conflict, "The problem is resolved already, and kept as it was closed.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [return: Summary("The problem afterwards")]
    public async ValueTask<AdminProblem> Resolve([Summary("The number of the problem")] long id, ProblemDecision? body)
    {
        var problem = await problems.ResolveAsync(id, body?.Note);

        logger.ProblemResolved(id);

        return AdminProblem.Of(problem, detailed: true);
    }

}
