using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Problems.Model;

using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Services.Problems;

/// <summary>
/// Writes into the log what became of a problem by itself: that it was opened,
/// that it went.
/// </summary>
/// <remarks>
/// What the operator does to one is logged by the door they did it through,
/// as everything they do is - not again here.
/// </remarks>
public sealed class ProblemLog(ILogger<ProblemLog> logger) : IProblemObserver
{

    public ValueTask ChangedAsync(ProblemTransition transition, CancellationToken cancellation = default)
    {
        var problem = transition.Problem;

        var kind = ProblemKindNames.Name(problem.Kind);

        if (transition.Opened)
        {
            if (problem.Lambda is { } lambda)
            {
                logger.LogWarning("Opened problem #{Problem} {Kind} of lambda {Lambda}: {Summary}", problem.Id, kind, lambda.PublicKey, problem.Summary);
            }
            else
            {
                logger.LogWarning("Opened problem #{Problem} {Kind}: {Summary}", problem.Id, kind, problem.Summary);
            }
        }
        else if (transition.Resolved && problem.Trail.Resolution != ProblemResolution.Operator)
        {
            logger.LogInformation("Resolved problem #{Problem} {Kind} as {Resolution}", problem.Id, kind, ProblemResolutionNames.Name(problem.Trail.Resolution));
        }

        return ValueTask.CompletedTask;
    }

}
