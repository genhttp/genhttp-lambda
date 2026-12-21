namespace GenHTTP.Lambda.Services.Deployment.Compilation;

/// <summary>
/// The warnings of the compiler that say nothing about the code of a lambda,
/// kept quiet wherever it is compiled: on the platform, and in every project
/// it is written out as - a clone, an export, a published source.
/// </summary>
/// <remarks>
/// One list for both, since an agent does what a warning asks: one the
/// platform keeps quiet and a clone does not would have it change code that
/// is fine, and one a clone keeps quiet and the platform does not would only
/// be seen once pushed.
/// </remarks>
internal static class BenignWarnings
{

    /// <summary>
    /// The ids of the warnings, as the compiler and a project's <c>NoWarn</c> name them.
    /// </summary>
    internal static IReadOnlyList<string> Ids { get; } =
    [
        // "async method lacks await": most snippets are plain synchronous code,
        // and the snippet of a clone is always BuildAsync(), awaiting or not
        "CS1998",
        // "the using directive appeared previously": every file imports the
        // modules and what lambdas use most (ModuleCatalog.Imports) beside the
        // author's usings, which a local build of a clone needs - saying so
        // would only tell agents to remove them
        "CS0105"
    ];

}
