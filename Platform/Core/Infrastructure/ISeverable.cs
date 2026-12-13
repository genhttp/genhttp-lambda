namespace GenHTTP.Lambda.Infrastructure;

/// <summary>
/// What the platform hands the code of a lambda - its workspace, its secrets,
/// its database - and takes back once it is gone.
/// </summary>
/// <remarks>
/// A compiled lambda stays in the process for good, and so does whatever its
/// code put into a static field of its own: a <c>Workspace</c> kept there
/// would keep the platform it leads to alive after the platform is gone.
/// Severed, it lets go of it, and answers like one that was never connected:
/// not available here.
/// </remarks>
internal interface ISeverable
{

    /// <summary>
    /// Lets go of what leads to the platform.
    /// </summary>
    void Sever();

}
