using Acme.Colleagues;

using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;

using Microsoft.Extensions.DependencyInjection;

namespace GenHTTP.Lambda.Enterprise;

/// <summary>
/// A capability of the organization's own: its staff directory, which the
/// code of a lambda reaches as <c>Colleagues</c> once the operator lets it.
/// </summary>
/// <remarks>
/// <para>
/// The platform knows nothing of it but what it says of itself here, and
/// treats it as it treats its own: the panel decides about it per tier and
/// per lambda, the editor shows where it stands and asks for it, agents read
/// its guide, and a lambda that may not use it is compiled without the
/// contract, so its code cannot name it.
/// </para>
/// <para>
/// It is about people, so every tier with owners asks the operator first,
/// and the installation's own lambdas and the demos get nothing - which the
/// operator may change in the panel. It keeps nothing of a lambda's, so there
/// is nothing to switch on: allowed is usable.
/// </para>
/// <para>
/// The directory is the host's: registered in its services, configured once,
/// and handed to every lambda allowed to use it as the contract alone. The
/// organization has no package feed in this sample, so a project exported
/// from a lambda carries the contract as source, with a stand-in that
/// implements it there (<c>Export/LocalColleagues.cs</c>).
/// </para>
/// </remarks>
public sealed class ColleaguesCapability : ICapability
{
    private readonly IColleagues _directory;

    #region Initialization

    private ColleaguesCapability(IColleagues directory)
    {
        _directory = directory;
    }

    /// <summary>
    /// The capability, built by the platform once its services are there.
    /// </summary>
    public static ICapabilityBuilder Create() => new Builder();

    #endregion

    #region Get-/Setters

    public string Id => "colleagues";

    public CapabilityInfo Info { get; } = new("Staff directory",
                                              "Looks up the people who work here in the organization's directory: their name, team, email and phone.",
                                              SimpleName: "Colleagues",
                                              SimpleSummary: "Lets your app find the people who work here - their name, team, email and phone.",
                                              RequestHint: "Which people the app looks up, what it shows of them, and to whom.",
                                              Defaults: new Dictionary<LambdaTier, CapabilityRule>
                                              {
                                                  [LambdaTier.Sandbox] = CapabilityRule.Ask,
                                                  [LambdaTier.Production] = CapabilityRule.Ask
                                              });

    /// <remarks>
    /// What lambdas may use of it is its surface: the namespace of the
    /// contract and of what it returns, which is all its assembly holds.
    /// Nothing else is offered of it, and it claims nothing of what every
    /// lambda is handed; a lambda chooses nothing it reaches through it
    /// beyond whom it looks up, so it names nothing it chooses.
    /// </remarks>
    public CapabilityCompilation Compilation { get; } = new([typeof(IColleagues).Assembly], ["Acme.Colleagues"],
                                                            new CapabilitySurface([], ["Acme.Colleagues"], [], CapabilityClaim.Nothing, []),
                                                            new CapabilityBinding("Colleagues", typeof(IColleagues)));

    /// <remarks>
    /// Read as a project is packed and let go of after: the sources are
    /// embedded in this assembly, not held in memory for as long as it runs.
    /// </remarks>
    public CapabilityExport Export => new([], [Carried("IColleagues.cs"), Carried("Colleague.cs"), Carried("LocalColleagues.cs")], "new LocalColleagues()");

    #endregion

    #region Functionality

    public string Guide(CapabilityGuideContext context) => """
        The organization's staff directory, read only: the people who work here.

        - await Colleagues.FindAsync("design") lists those whose name or department contains the text, ignoring case - at most twenty, by name. await Colleagues.ReadAsync("ada@example.com") reads one by email, or null.
        - A Colleague has Name, Email, Department and Phone (null where they have none), in the namespace Acme.Colleagues.
        - It is about people: show only what the app needs, to the people it is for. Say both when asking for it.
        """;

    public object? Bind(DataScope scope) => _directory;

    #endregion

    #region Helpers

    private static CapabilityFile Carried(string name)
    {
        using var stream = typeof(ColleaguesCapability).Assembly.GetManifestResourceStream($"Colleagues/{name}")
                           ?? throw new InvalidOperationException($"The source {name} is not embedded in the sample.");

        using var reader = new StreamReader(stream);

        return new CapabilityFile($"Colleagues/{name}", reader.ReadToEnd().ReplaceLineEndings("\n"));
    }

    #endregion

    /// <summary>
    /// Takes the directory from the host's services as the platform builds
    /// the capability.
    /// </summary>
    private sealed class Builder : ICapabilityBuilder
    {

        public ICapability Build(CapabilityContext context) => new ColleaguesCapability(context.Services.GetRequiredService<StaffDirectory>());

    }

}
