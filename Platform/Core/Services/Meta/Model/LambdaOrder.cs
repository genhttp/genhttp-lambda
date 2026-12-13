namespace GenHTTP.Lambda.Services.Meta.Model;

/// <summary>
/// The orders the listing comes in.
/// </summary>
public enum LambdaOrder
{

    /// <summary>The newest first.</summary>
    Newest,

    /// <summary>The oldest first.</summary>
    Oldest,

    /// <summary>The one changed most recently first.</summary>
    Changed,

    /// <summary>The one visited most recently first, as the sweep last wrote it down; never visited last.</summary>
    Visited,

    /// <summary>By public key, alphabetically.</summary>
    Key,

    /// <summary>
    /// The one that answered the most requests since the server came up first;
    /// counted in memory, so ranked by the operator's overview rather than by
    /// the catalog (see <c>IOperatorOverview.ListAsync</c>).
    /// </summary>
    Requests,

    /// <summary>The one that failed the most requests since the server came up first, ranked as <see cref="Requests"/> is.</summary>
    Errors

}
