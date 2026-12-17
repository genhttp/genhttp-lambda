using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Capabilities;
using GenHTTP.Lambda.Capabilities.Serialization;
using GenHTTP.Lambda.Services.Deployment.Model;

namespace GenHTTP.Lambda.Services.Deployment.Compilation;

/// <summary>
/// What a lambda is compiled with of the capabilities: the members, imports
/// and assemblies of those it may use, and none of the others.
/// </summary>
/// <remarks>
/// A capability the lambda may not use is not there to be named - its member
/// is not generated, its namespaces are not imported, its assemblies are not
/// handed to the compiler - so code that uses it does not compile, and says
/// why (<see cref="Withheld"/>). Its resources are the lambda's whatever it
/// may use: they are not a capability.
///
/// Assemblies are compared by their simple names, as the references are
/// (<see cref="ReferenceProvider"/>).
/// </remarks>
/// <param name="Members">What the code reaches of the platform's by name: its resources, and the members of what it may use</param>
/// <param name="Namespaces">What every file imports of what it may use</param>
/// <param name="Handed">The assemblies of what it may use, by where they are, handed to the compiler where the process has not</param>
/// <param name="Taken">The simple names of the assemblies of what it may not use, taken away from what it is handed</param>
/// <param name="Granted">What it may use, whose surfaces say what of it the code reaches</param>
/// <param name="Withheld">What it may not use, to say what code that uses it needs, and whose claims are refused</param>
/// <param name="Connects">Whether it may connect to other servers, which the code guard checks too</param>
internal sealed record CapabilityGate(IReadOnlyList<LambdaMember> Members, IReadOnlyList<string> Namespaces, IReadOnlyList<string> Handed,
                                      IReadOnlySet<string> Taken, IReadOnlyList<ICapability> Granted, IReadOnlyList<ICapability> Withheld, bool Connects)
{

    #region Functionality

    /// <summary>
    /// A gate that hands nothing of a capability and takes nothing away: the
    /// resources alone, and what every lambda is compiled against.
    /// </summary>
    internal static CapabilityGate Nothing { get; } = new([new(LambdaSurface.Resources, typeof(ILambdaResources)), new(LambdaSurface.Serializer, typeof(ILambdaSerialization))], [], [],
                                                          new HashSet<string>(StringComparer.OrdinalIgnoreCase), [], [], false);

    /// <summary>
    /// The gate of a lambda with these settings among these capabilities.
    /// </summary>
    internal static CapabilityGate Of(IReadOnlyList<ICapability> installed, BuildSettings settings)
    {
        var granted = installed.Where(c => settings.Grants(c.Id)).ToList();

        var withheld = installed.Where(c => !settings.Grants(c.Id)).ToList();

        var members = new List<LambdaMember>
        {
            new(LambdaSurface.Resources, typeof(ILambdaResources)),
            new(LambdaSurface.Serializer, typeof(ILambdaSerialization))
        };

        members.AddRange(granted.Select(c => c.Compilation.Binding).OfType<CapabilityBinding>().Select(b => new LambdaMember(b.MemberName, b.ContractType)));

        var handed = granted.SelectMany(c => c.Compilation.Assemblies.Concat(c.Compilation.Binding is { } binding ? [binding.ContractType.Assembly] : []))
                            .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location))
                            .Select(a => a.Location)
                            .Distinct(StringComparer.Ordinal)
                            .ToList();

        // what two capabilities share is handed where either is granted, and
        // the contracts of the platform's own with the resources, which every
        // lambda has
        var keep = new HashSet<string>(handed.Select(Path.GetFileNameWithoutExtension).OfType<string>(), StringComparer.OrdinalIgnoreCase)
        {
            typeof(ILambdaResources).Assembly.GetName().Name!
        };

        // the contract of one withheld as well: a host's package is among the
        // assemblies of the process, which every lambda is handed otherwise
        var taken = withheld.SelectMany(c => c.Compilation.Assemblies.Concat(c.Compilation.Binding is { } binding ? [binding.ContractType.Assembly] : []))
                            .Select(a => a.GetName().Name)
                            .OfType<string>()
                            .Where(n => !keep.Contains(n))
                            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var namespaces = granted.SelectMany(c => c.Compilation.Namespaces).Distinct(StringComparer.Ordinal).ToList();

        return new CapabilityGate(members, namespaces, handed, taken, granted, withheld, settings.Grants(Capabilities.CapabilityIds.Connectivity));
    }

    /// <summary>
    /// What the references are kept apart by: two gates that take and hand
    /// the same are compiled against the same.
    /// </summary>
    internal string References => $"{string.Join(';', Taken.Order(StringComparer.OrdinalIgnoreCase))}|{string.Join(';', Handed.Order(StringComparer.Ordinal))}";

    #endregion

}
