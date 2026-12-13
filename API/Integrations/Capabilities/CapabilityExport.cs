namespace GenHTTP.Lambda.Api.Capabilities;

/// <summary>
/// What a project exported from a lambda - a download, a clone - needs to
/// compile and run the code that uses a capability without the platform.
/// </summary>
/// <remarks>
/// Either packages, or the source of the contract and of a stand-in that
/// implements it locally - reading what it needs from environment variables,
/// say - for a capability that has no package on a feed the project could
/// restore from.
/// </remarks>
/// <param name="Packages">The packages the project references</param>
/// <param name="Files">The source files the project carries, below <c>Platform/Capabilities/</c></param>
/// <param name="LocalSetup">
/// The C# expression the member of the binding is set to in the project - <c>new LocalOrders()</c> - or nothing
/// for a capability without a binding
/// </param>
public sealed record CapabilityExport(
    IReadOnlyList<CapabilityPackage> Packages,
    IReadOnlyList<CapabilityFile> Files,
    string? LocalSetup = null
)
{

    /// <summary>
    /// What a capability that is only what the lambda is compiled with needs
    /// in a project: nothing.
    /// </summary>
    public static CapabilityExport None { get; } = new([], []);

}
