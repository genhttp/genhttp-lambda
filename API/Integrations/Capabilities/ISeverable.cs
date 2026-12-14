namespace GenHTTP.Lambda.Api.Capabilities;

/// <summary>
/// What a capability hands the code of a lambda (<see cref="ICapability.Bind"/>)
/// that leads to the platform or to what the host made for it, and so lets
/// go of it once the platform is gone.
/// </summary>
/// <remarks>
/// A compiled lambda stays in the process for good, and so does whatever its
/// code put into a static field of its own. The member a lambda reaches its
/// capability through is taken back as its platform is disposed, but a
/// binding kept elsewhere by the code would keep what it holds alive - and,
/// where several platforms run in one process, a platform that is gone with
/// it. A binding that holds a service, a client or the context of a
/// capability (<see cref="CapabilityContext"/>) implements this; one that
/// holds nothing of the kind need not. Severed, it lets go of all of it and
/// refuses whatever it is asked, as one that was never connected: not
/// available here. The platform's own bindings - the workspace, the secrets,
/// the database - are severed so.
/// </remarks>
public interface ISeverable
{

    /// <summary>
    /// Lets go of what leads to the platform or to the host.
    /// </summary>
    /// <remarks>
    /// Called once, as the platform is disposed, and possibly while the
    /// lambda still calls the binding: what it is asked afterwards is refused.
    /// </remarks>
    void Sever();

}
