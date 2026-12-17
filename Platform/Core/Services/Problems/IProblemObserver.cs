using GenHTTP.Lambda.Services.Problems.Model;

namespace GenHTTP.Lambda.Services.Problems;

/// <summary>
/// Is told whenever a problem changes its state: opened, dismissed, resolved.
/// </summary>
/// <remarks>
/// Every change of state goes through one place (<see cref="ProblemRecords"/>),
/// which tells every observer the container has once the change is written -
/// by the server whose write made it, so a change is told once however many
/// servers saw the problem. What would tell somebody else - a mail, a hook -
/// is an observer, added without anything that notices or resolves a
/// problem changing. One that fails is said in the log and keeps no other
/// from being told.
/// </remarks>
public interface IProblemObserver
{

    ValueTask ChangedAsync(ProblemTransition transition, CancellationToken cancellation = default);

}
