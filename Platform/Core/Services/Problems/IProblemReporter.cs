using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Problems.Model;

namespace GenHTTP.Lambda.Services.Problems;

/// <summary>
/// Where whatever notices a problem - a build that failed, a job, a demo -
/// says so, and says so again once it works.
/// </summary>
/// <remarks>
/// Returns at once and never throws: a request to a lambda may be what
/// noticed, and nothing is written while it waits. What is said is held in
/// memory and written by a job (<see cref="ProblemJob"/>) or as the operator
/// reads the problems. Takes nothing of the platform's, so any service may
/// take it without the container going round in a circle.
/// </remarks>
public interface IProblemReporter
{

    /// <summary>
    /// Something went wrong, made by <see cref="ProblemNotices"/>.
    /// </summary>
    void Notice(ProblemNotice notice);

    /// <summary>
    /// What a problem of this kind and subject is about works, as this server
    /// sees it - the problem is resolved where it is open or dismissed, and
    /// this server runs the release that saw it fail or a newer one.
    /// </summary>
    void Recover(ProblemKind kind, string subject);

}
