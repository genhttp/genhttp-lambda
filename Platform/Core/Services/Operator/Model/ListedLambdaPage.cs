namespace GenHTTP.Lambda.Services.Operator.Model;

/// <summary>
/// One page of the lambdas on the installation as the operator lists them,
/// each with what it has been doing since the server came up.
/// </summary>
/// <param name="Lambdas">The page that was asked for</param>
/// <param name="Matched">How many the search found, which is what the pages are counted from</param>
/// <param name="Total">How many there are in total, search or no search</param>
/// <param name="Deployed">How many of the total are online</param>
public sealed record ListedLambdaPage(
    IReadOnlyList<ListedLambda> Lambdas,
    int Matched,
    int Total,
    int Deployed
);
