namespace GenHTTP.Lambda.Api.Capabilities;

/// <summary>
/// Something a lambda may use of the platform beyond its own code - a
/// database, a workspace, its secrets, connecting to other servers, or a
/// system of the organization that runs the installation - and that the
/// operator governs.
/// </summary>
/// <remarks>
/// A capability describes itself, so the platform can show it, explain it
/// and decide about it without knowing it: what it is called and allows by
/// default (<see cref="Info"/>), what a lambda is compiled with once it may
/// use it (<see cref="Compilation"/>), what a project exported from a lambda
/// needs to run it elsewhere (<see cref="Export"/>), and what an agent is
/// taught of it (<see cref="Guide"/>).
///
/// Whether a lambda may use it is the operator's: a rule per tier, and a
/// grant or a refusal per lambda that comes first. A lambda that may not is
/// compiled without it, so its code cannot reach it. One that may is handed
/// what <see cref="Bind"/> returns as it is started.
///
/// Lambda code never changes when what implements a capability does: it is
/// compiled against the contract (<see cref="CapabilityBinding.ContractType"/>),
/// never against the capability.
/// </remarks>
public interface ICapability
{

    /// <summary>
    /// Names the capability for good: in the records, the API, the tools and
    /// the settings it is saved in.
    /// </summary>
    /// <remarks>
    /// Lower case letters, digits and dashes, starting with a letter -
    /// <c>database</c>, <c>connectivity</c>, <c>acme-orders</c>. Never
    /// changed once lambdas were granted it: what was decided about them is
    /// kept by this name.
    /// </remarks>
    string Id { get; }

    /// <summary>
    /// What the capability is called and does, and what it allows by default.
    /// </summary>
    CapabilityInfo Info { get; }

    /// <summary>
    /// What a lambda is compiled with once it may use the capability.
    /// </summary>
    CapabilityCompilation Compilation { get; }

    /// <summary>
    /// What a project exported from a lambda needs to compile and run the
    /// code that uses the capability elsewhere.
    /// </summary>
    /// <remarks>
    /// Asked for as a project is packed - a download, a clone, a commit - and
    /// let go of after: a capability may read its files then rather than
    /// hold them for as long as it is installed.
    /// </remarks>
    CapabilityExport Export { get; }

    /// <summary>
    /// The whole of what an agent is told about the capability, in Markdown:
    /// its contract, an example, and what to keep in mind.
    /// </summary>
    /// <remarks>
    /// Asked for on demand (<c>read_capability</c>), before anything was
    /// requested or granted, so an agent can tell whether the capability
    /// serves what its user wants and write a request the operator can decide
    /// on. Synchronous: it describes, and reaches nothing.
    /// </remarks>
    string Guide(CapabilityGuideContext context);

    /// <summary>
    /// What a lambda, or the preview of one of its features, is handed to use
    /// the capability with: an implementation of the contract
    /// (<see cref="CapabilityBinding.ContractType"/>), bound to whose data or
    /// whose requests it serves.
    /// </summary>
    /// <remarks>
    /// Called as the lambda is started, so only allocates: whatever reaches
    /// infrastructure happens once the lambda calls it, awaited. The preview
    /// of a feature gets a scope of its own, which a capability with side
    /// effects may use to keep a preview from doing for real what the lambda
    /// does. Nothing for a capability without a binding, such as connecting
    /// to other servers, which is only what the lambda is compiled with.
    /// </remarks>
    object? Bind(DataScope scope);

}
