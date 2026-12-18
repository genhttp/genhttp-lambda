using System.Reflection;
using System.Text.RegularExpressions;

using GenHTTP.Lambda.Api.Agents;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Api.Databases;
using GenHTTP.Lambda.Api.Files;
using GenHTTP.Lambda.Api.Secrets;
using GenHTTP.Lambda.Configuration;
using GenHTTP.Lambda.Services.Data;
using GenHTTP.Lambda.Services.Deployment;
using GenHTTP.Lambda.Services.Deployment.Compilation;
using GenHTTP.Lambda.Services.Deployment.Model;
using GenHTTP.Lambda.Services.Meta;

using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// The capabilities of the installation, built once and checked as the
/// platform starts.
/// </summary>
/// <remarks>
/// <para>
/// The platform's own come first - the database, the workspace, the secrets
/// and connectivity - and then the host's, in the order it named them. A
/// host's capability is built with what <see cref="CapabilityContext"/> holds,
/// never with the platform's own services.
/// </para>
/// <para>
/// A capability that would break what every lambda is compiled with, or
/// another capability, is refused here, so the platform does not start rather
/// than compile lambdas wrongly: an id or a member that is taken, a contract
/// that is no interface, an assembly of the framework, of GenHTTP or of the
/// host that every lambda is handed anyway - gating it would take it from all
/// of them - or one another capability hands.
/// </para>
/// </remarks>
public sealed partial class CapabilityRegistry : ICapabilityCatalog
{
    /// <summary>
    /// What the code of every lambda is handed besides, which no capability may name.
    /// </summary>
    private static readonly HashSet<string> Reserved = ["Resources", "Assets", "Serializer", "LambdaEnvironment", "LambdaScope", "UseDatabase", "Project", "Platform"];

    private readonly Dictionary<string, ICapability> _byId = new(StringComparer.Ordinal);

    #region Get-/Setters

    public IReadOnlyList<ICapability> Installed { get; }

    public IReadOnlyList<ExportedCapability> Exports => [.. Installed.Select(ExportedCapability.Of)];

    #endregion

    #region Initialization

    public CapabilityRegistry(DatabaseCapability database, WorkspaceCapability workspace, SecretsCapability secrets, ConnectivityCapability connectivity,
                              AgentCapability agent, CapabilityHosting hosting, LambdaOptions options, ILoggerFactory loggers, IDatabaseProvider databases,
                              IFileProvider files, ISecretProvider secretKeeper, PlatformCapabilityLimits limits, IAgentProvider? agentProvider = null)
    {
        var all = new List<ICapability> { database, workspace, secrets, connectivity };

        // Installed conditionally when the configured agent integration supports app tasks,
        // independent of transient runner reachability at startup.
        if (agentProvider?.Tasks != null)
        {
            all.Add(agent);
        }

        var context = new CapabilityContext(options.DataDirectory, loggers, hosting.Services ?? NoServices.Instance, databases, files, secretKeeper, limits);

        foreach (var builder in hosting.Builders)
        {
            all.Add(builder.Build(context));
        }

        var claimed = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var capability in all)
        {
            Check(capability, all, claimed);

            _byId[capability.Id] = capability;
        }

        // a member is reached in every file of a lambda before the namespaces
        // at the top - through a using static in the lambda's own, or as one
        // of the snippet's class - so one named like a namespace a lambda
        // imports would hide that namespace from all of its code
        var roots = ModuleCatalog.Imports.Concat(all.SelectMany(c => c.Compilation.Namespaces)).Select(n => n.Split('.')[0]).ToHashSet(StringComparer.Ordinal);

        if (all.FirstOrDefault(c => c.Compilation.Binding is { } binding && roots.Contains(binding.MemberName)) is { } hidden)
        {
            throw Refused(hidden, $"'{hidden.Compilation.Binding!.MemberName}' is also a namespace a lambda imports, which the member would hide in every file");
        }

        Installed = all;
    }

    #endregion

    #region Functionality

    public ICapability? Find(string? id) => id != null && _byId.TryGetValue(CapabilityIds.Of(id), out var found) ? found : null;

    public ICapability Require(string? id)
        => Find(id) ?? throw LambdaException.NotFound($"There is no capability called '{id}'. There is: {string.Join(", ", Installed.Select(c => c.Id))}.");

    public string SwitchedOffReason(ICapability capability) => capability.Id switch
    {
        CapabilityIds.Workspace => DataKinds.WorkspaceOff,
        CapabilityIds.Database => DataKinds.DatabaseOff,
        CapabilityIds.Secrets => DataKinds.SecretsOff,
        _ => $"The capability '{capability.Id}' ({capability.Info.Name}) of this lambda is switched off. Switch it on in the editor, with enable_capability '{capability.Id}' (MCP) or with PUT /api/v1/lambdas/{{privateKey}}/capabilities/{capability.Id}."
    };

    #endregion

    #region Checks

    [GeneratedRegex("^[a-z][a-z0-9-]{0,39}$")]
    private static partial Regex IdPattern();

    [GeneratedRegex("^[A-Z][A-Za-z0-9]{0,39}$")]
    private static partial Regex MemberPattern();

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)*$")]
    private static partial Regex NamespacePattern();

    [GeneratedRegex(@"^[A-Za-z0-9_-]+(/[A-Za-z0-9_-]+)*\.cs$")]
    private static partial Regex FilePattern();

    /// <param name="installed">Every capability there is, this one among them</param>
    /// <param name="claimed">What the capabilities checked before take: ids, members, assemblies, files and claims, by what took them</param>
    private void Check(ICapability capability, IReadOnlyList<ICapability> installed, Dictionary<string, string> claimed)
    {
        var id = capability.Id;

        var builtIn = CapabilityIds.IsBuiltIn(id) && capability.GetType().Assembly == typeof(CapabilityRegistry).Assembly;

        if (id == null || !IdPattern().IsMatch(id))
        {
            throw Refused(capability, $"its id '{id}' is no id: lower case letters, digits and dashes, starting with a letter, at most 40");
        }

        if (_byId.ContainsKey(id))
        {
            throw Refused(capability, $"the id '{id}' is taken by another capability");
        }

        var info = capability.Info;

        if (string.IsNullOrWhiteSpace(info.Name) || string.IsNullOrWhiteSpace(info.Summary))
        {
            throw Refused(capability, "it has no name or no summary");
        }

        if (info.BuiltIn != builtIn)
        {
            throw Refused(capability, "only the platform's own capabilities are built in");
        }

        var compilation = capability.Compilation;

        if (compilation.Namespaces.FirstOrDefault(n => !NamespacePattern().IsMatch(n)) is { } wrong)
        {
            throw Refused(capability, $"'{wrong}' is no namespace");
        }

        var assemblies = compilation.Assemblies.ToList();

        if (compilation.Binding is { } binding)
        {
            if (!MemberPattern().IsMatch(binding.MemberName) || Reserved.Contains(binding.MemberName))
            {
                throw Refused(capability, $"'{binding.MemberName}' cannot be a member of a lambda: an identifier starting with a capital letter, not one of {string.Join(", ", Reserved)}");
            }

            Claim(claimed, "member " + binding.MemberName, capability);

            if (!binding.ContractType.IsInterface)
            {
                throw Refused(capability, $"its contract {binding.ContractType.FullName} is no interface");
            }

            if (!builtIn)
            {
                assemblies.Add(binding.ContractType.Assembly);

                if (capability.Export.LocalSetup == null)
                {
                    throw Refused(capability, "it has a member but says nothing of what the member is in a project exported from a lambda (CapabilityExport.LocalSetup)");
                }
            }
        }

        if (!builtIn)
        {
            foreach (var assembly in assemblies.Distinct())
            {
                if (Kept(assembly) is { } reason)
                {
                    throw Refused(capability, $"it hands the assembly {assembly.GetName().Name}, {reason}");
                }

                Claim(claimed, "assembly " + assembly.GetName().Name, capability);
            }
        }

        foreach (var file in capability.Export.Files)
        {
            if (!FilePattern().IsMatch(file.Path))
            {
                throw Refused(capability, $"'{file.Path}' is no path of a C# file below Platform/Capabilities/");
            }

            if (ProjectPacker.OwnFiles.Contains(file.Path))
            {
                throw Refused(capability, $"'{file.Path}' is a file every exported project carries of its own");
            }

            Claim(claimed, "file " + file.Path.ToLowerInvariant(), capability);
        }

        if (SurfaceCheck.Inspect(capability, installed, claimed) is { Count: > 0 } problems)
        {
            throw Refused(capability, string.Join("; ", problems));
        }
    }

    /// <summary>
    /// Why an assembly cannot be handed to some lambdas only, or nothing
    /// where it can.
    /// </summary>
    private static string? Kept(Assembly assembly)
    {
        if (assembly.IsDynamic || string.IsNullOrEmpty(assembly.Location))
        {
            return "which is not a file the compiler could read";
        }

        var name = assembly.GetName().Name ?? string.Empty;

        if (name.StartsWith("GenHTTP.", StringComparison.OrdinalIgnoreCase) || assembly == Assembly.GetEntryAssembly())
        {
            return "which is GenHTTP's or the host's: a contract lives in an assembly of its own";
        }

        var framework = Path.GetDirectoryName(typeof(object).Assembly.Location);

        if (string.Equals(Path.GetDirectoryName(assembly.Location), framework, StringComparison.Ordinal))
        {
            return "which is the framework's and handed to every lambda";
        }

        return null;
    }

    private static void Claim(Dictionary<string, string> claimed, string what, ICapability capability)
    {
        if (claimed.TryGetValue(what, out var owner))
        {
            throw Refused(capability, $"the {what} is taken by the capability '{owner}'");
        }

        claimed[what] = capability.Id;
    }

    private static InvalidOperationException Refused(ICapability capability, string why)
        => new($"The capability '{capability.Id}' ({capability.GetType().FullName}) cannot be installed: {why}.");

    #endregion

}

/// <summary>
/// The services of a host that registered none.
/// </summary>
file sealed class NoServices : IServiceProvider
{

    public static NoServices Instance { get; } = new();

    public object? GetService(Type serviceType) => null;

}
