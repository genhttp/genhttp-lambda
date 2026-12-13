namespace GenHTTP.Lambda.Services.Deployment.Compilation;

/// <summary>
/// A name the code of a lambda reaches something of the platform's by -
/// <c>Workspace</c>, <c>Database</c> - and the contract it is typed by.
/// </summary>
/// <remarks>
/// Generated into every lambda as a member of <c>LambdaEnvironment</c>, and
/// imported into each of its files, so the code names a contract and never
/// a class of the platform's: the same code compiles against what an
/// exported project puts there.
/// </remarks>
/// <param name="Name">What the code calls it</param>
/// <param name="Contract">The interface it is typed by, which the lambda is compiled against</param>
internal sealed record LambdaMember(string Name, Type Contract);
