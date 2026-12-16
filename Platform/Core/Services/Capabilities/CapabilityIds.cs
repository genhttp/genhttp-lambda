namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// The ids of the capabilities the platform brings, as they are stored and
/// named on the wire.
/// </summary>
/// <remarks>
/// The data capabilities keep the names their kinds of data had, so what was
/// switched on before is read as switched on still.
/// </remarks>
public static class CapabilityIds
{

    public const string Database = "database";

    public const string Workspace = "workspace";

    public const string Secrets = "secrets";

    public const string Connectivity = "connectivity";

    public const string Agent = "agent";

    /// <summary>
    /// Every one of them, in the order they are shown: the data first, the
    /// database leading since records are what most lambdas keep.
    /// </summary>
    public static IReadOnlyList<string> BuiltIn { get; } = [Database, Workspace, Secrets, Connectivity, Agent];

    /// <summary>
    /// Whether the platform brings the capability of this id.
    /// </summary>
    public static bool IsBuiltIn(string id) => BuiltIn.Contains(id);

    /// <summary>
    /// An id as somebody wrote it, the way it is stored: an agent may well
    /// write 'Database'.
    /// </summary>
    public static string Of(string id) => id.Trim().ToLowerInvariant();

}
