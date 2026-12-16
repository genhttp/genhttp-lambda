using System.Reflection;

using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Capabilities;
using GenHTTP.Lambda.Services.Deployment.Compilation;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// Checks the surface of a capability as the platform starts: that what it
/// names is there and where it may be, and that its contract hands a lambda
/// nothing the capability does not allow.
/// </summary>
/// <remarks>
/// <para>
/// A surface that names nothing allows or refuses nothing, and one that
/// names what is not the capability's would decide about what every lambda
/// is handed - a capability's types, members and namespaces are in its own
/// assemblies, its claims in those every lambda has and no capability owns.
/// Either is a mistake of whoever wrote the capability, said as the platform
/// starts rather than found by a lambda that compiles when it should not.
/// </para>
/// <para>
/// The contract is walked as far as it leads into what is the capability's:
/// every type a member of it takes or returns, and those of the types that
/// are its own or claimed, at any depth. What it hands over that a lambda
/// granted the capability may not use - a type of another capability, one
/// of its own its surface does not offer, one the platform refuses wherever
/// it turns up - is said with the member that hands it over.
/// </para>
/// </remarks>
internal static class SurfaceCheck
{
    private const BindingFlags Visible = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    /// <summary>
    /// The assembly of the contracts every lambda is compiled with, which no
    /// capability owns.
    /// </summary>
    private static readonly Assembly Contracts = typeof(ILambdaResources).Assembly;

    #region Functionality

    /// <summary>
    /// What is wrong with the surface of a capability among those installed,
    /// said for whoever installs it.
    /// </summary>
    /// <param name="claimed">What the capabilities checked before claim, by what took it</param>
    internal static IReadOnlyList<string> Inspect(ICapability capability, IReadOnlyList<ICapability> installed, Dictionary<string, string> claimed)
    {
        var problems = new List<string>();

        var surface = capability.Compilation.Surface;

        if (surface == null)
        {
            return ["it has no surface (CapabilityCompilation.Surface)"];
        }

        var own = Own(capability);

        var others = installed.Where(c => c != capability).ToList();

        foreach (var assembly in surface.Assemblies)
        {
            if (!own.Contains(assembly))
            {
                problems.Add($"its surface offers the assembly {assembly.GetName().Name}, which is not its own ({Names(own)})");
            }
        }

        foreach (var space in surface.Namespaces)
        {
            if (!own.Any(a => Exported(a).Any(t => t.Namespace == space)))
            {
                problems.Add($"its surface offers the namespace '{space}', which has no public type in its own assemblies ({Names(own)})");
            }
        }

        foreach (var type in surface.Types)
        {
            if (!type.IsVisible || !own.Contains(type.Assembly))
            {
                problems.Add($"its surface offers {type.FullName}, which is no public type of its own assemblies ({Names(own)})");
            }
        }

        var claims = surface.Claims;

        foreach (var space in claims.Namespaces)
        {
            Claim(claimed, $"namespace '{space}'", capability, problems);

            var holding = Handed(installed).Where(a => Exported(a).Any(t => t.Namespace == space)).ToList();

            if (holding.Count == 0)
            {
                problems.Add($"it claims the namespace '{space}', which has no public type in what every lambda is handed");
            }
        }

        foreach (var type in claims.Types)
        {
            Claim(claimed, $"type {type.FullName}", capability, problems);

            if (!type.IsVisible)
            {
                problems.Add($"it claims {type.FullName}, which is no public type");
            }
            else if (Owner(type.Assembly, installed) is { } owner)
            {
                problems.Add($"it claims {type.FullName}, which is in an assembly of the capability '{owner.Id}': {Hint(owner, capability)}");
            }
        }

        foreach (var member in claims.Members)
        {
            Claim(claimed, $"member {SymbolKey.Of(member)}", capability, problems);

            if (member.DeclaringType is not { IsVisible: true } declaring || !IsPublic(member))
            {
                problems.Add($"it claims {Display(member)}, which is no public member");
            }
            else if (Owner(declaring.Assembly, installed) is { } owner)
            {
                problems.Add($"it claims {Display(member)}, which is in an assembly of the capability '{owner.Id}': {Hint(owner, capability)}");
            }
        }

        foreach (var member in surface.Refused)
        {
            if (member.DeclaringType is not { } declaring || (!Offers(capability, own, declaring) && !Claims(capability, declaring) && !claims.Members.Contains(member)))
            {
                problems.Add($"it refuses {Display(member)}, which it neither offers nor claims");
            }
        }

        if (capability.Compilation.Binding is { } binding)
        {
            problems.AddRange(Exposed(capability, own, binding.ContractType, others));
        }

        return problems;
    }

    #endregion

    #region Contract

    /// <summary>
    /// What the contract of a capability hands a lambda that a lambda granted
    /// the capability may not use, with the member that hands it over.
    /// </summary>
    private static IEnumerable<string> Exposed(ICapability capability, IReadOnlySet<Assembly> own, Type contract, IReadOnlyList<ICapability> others)
    {
        var seen = new HashSet<Type>();

        var waiting = new Queue<Type>();

        waiting.Enqueue(Definition(contract));

        var said = new HashSet<string>(StringComparer.Ordinal);

        while (waiting.TryDequeue(out var type))
        {
            if (!seen.Add(type))
            {
                continue;
            }

            foreach (var (member, exposed) in Handing(type))
            {
                foreach (var part in Parts(exposed))
                {
                    if (Why(capability, own, contract, part, others) is { } why)
                    {
                        var problem = $"its contract hands over {part.FullName ?? part.Name} through {type.FullName}.{member}, {why}";

                        if (said.Add(problem))
                        {
                            yield return problem;
                        }

                        continue;
                    }

                    // further into what is the capability's, not into the
                    // platform's, which a lambda reaches as it reaches anything
                    if (own.Contains(part.Assembly) || Claims(capability, part))
                    {
                        waiting.Enqueue(part);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Why a lambda granted the capability may not use a type, or nothing.
    /// </summary>
    private static string? Why(ICapability capability, IReadOnlySet<Assembly> own, Type contract, Type type, IReadOnlyList<ICapability> others)
    {
        if (type == Definition(contract))
        {
            return null;
        }

        if (own.Contains(type.Assembly))
        {
            return Offers(capability, own, type) ? null : "which its surface does not offer";
        }

        if (Claims(capability, type))
        {
            return CodeGuard.RefusedAnywhere(type) is { } refused ? $"which the platform refuses to every lambda ({refused})" : null;
        }

        foreach (var other in others)
        {
            if (Claims(other, type) || Own(other).Contains(type.Assembly))
            {
                return $"which is the capability '{other.Id}''s";
            }
        }

        return CodeGuard.RefusedAnywhere(type) is { } why ? $"which the platform refuses to every lambda ({why})" : null;
    }

    /// <summary>
    /// The members of a type that hand something over, and what: what a
    /// method returns and takes, a property or field, an event's handler, a
    /// base type.
    /// </summary>
    private static IEnumerable<(string Member, Type Type)> Handing(Type type)
    {
        if (type.BaseType is { } baseType && baseType != typeof(object) && !type.IsValueType && !type.IsEnum)
        {
            yield return ("(its base type)", baseType);
        }

        foreach (var implemented in type.GetInterfaces())
        {
            yield return ("(an interface it implements)", implemented);
        }

        foreach (var member in type.GetMembers(Visible))
        {
            switch (member)
            {
                case MethodBase method when !method.IsSpecialName || method is ConstructorInfo:
                    if (method is MethodInfo { ReturnType: var returned })
                    {
                        yield return (method.Name, returned);
                    }

                    foreach (var parameter in method.GetParameters())
                    {
                        yield return (method.Name, parameter.ParameterType);
                    }

                    break;

                case PropertyInfo property when property.GetMethod?.IsPublic == true || property.SetMethod?.IsPublic == true:
                    yield return (property.Name, property.PropertyType);

                    foreach (var index in property.GetIndexParameters())
                    {
                        yield return (property.Name, index.ParameterType);
                    }

                    break;

                case FieldInfo field:
                    yield return (field.Name, field.FieldType);
                    break;

                case EventInfo { EventHandlerType: { } handler } handled:
                    yield return (handled.Name, handler);
                    break;
            }
        }
    }

    /// <summary>
    /// The types a type is made of: itself as declared, what it is an array
    /// or reference of, its type arguments.
    /// </summary>
    private static IEnumerable<Type> Parts(Type type)
    {
        if (type.HasElementType)
        {
            foreach (var part in Parts(type.GetElementType()!))
            {
                yield return part;
            }

            yield break;
        }

        if (type.IsGenericParameter)
        {
            yield break;
        }

        yield return Definition(type);

        if (type.IsGenericType)
        {
            foreach (var part in type.GetGenericArguments().SelectMany(Parts))
            {
                yield return part;
            }
        }
    }

    #endregion

    #region Helpers

    /// <summary>
    /// The assemblies of a capability: what a lambda that may use it is
    /// compiled with, and the assembly of its contract unless every lambda
    /// has that.
    /// </summary>
    internal static IReadOnlySet<Assembly> Own(ICapability capability)
    {
        var own = new HashSet<Assembly>(capability.Compilation.Assemblies);

        if (capability.Compilation.Binding is { ContractType.Assembly: var contracts })
        {
            own.Add(contracts);
        }

        own.Remove(Contracts);

        return own;
    }

    private static ICapability? Owner(Assembly assembly, IReadOnlyList<ICapability> installed)
        => installed.FirstOrDefault(c => Own(c).Contains(assembly));

    private static bool Offers(ICapability capability, IReadOnlySet<Assembly> own, Type type)
    {
        var surface = capability.Compilation.Surface;

        if (!own.Contains(type.Assembly))
        {
            return false;
        }

        if (surface.Assemblies.Contains(type.Assembly) || surface.Namespaces.Contains(Outermost(type).Namespace ?? string.Empty))
        {
            return true;
        }

        for (var current = Definition(type); current != null; current = current.DeclaringType)
        {
            if (surface.Types.Any(t => Definition(t) == current) || capability.Compilation.Binding is { } binding && Definition(binding.ContractType) == current)
            {
                return true;
            }
        }

        return false;
    }

    private static bool Claims(ICapability capability, Type type)
    {
        var claims = capability.Compilation.Surface.Claims;

        if (claims.Namespaces.Contains(Outermost(type).Namespace ?? string.Empty))
        {
            return true;
        }

        for (var current = Definition(type); current != null; current = current.DeclaringType)
        {
            if (claims.Types.Any(t => Definition(t) == current))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The assemblies a lambda is handed whatever it may use, as far as the
    /// process has loaded them: those of no capability.
    /// </summary>
    private static IEnumerable<Assembly> Handed(IReadOnlyList<ICapability> installed)
    {
        var owned = installed.SelectMany(Own).ToHashSet();

        return AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic && !owned.Contains(a));
    }

    private static IEnumerable<Type> Exported(Assembly assembly)
    {
        try
        {
            return assembly.GetExportedTypes();
        }
        catch (Exception e) when (e is NotSupportedException or ReflectionTypeLoadException or FileNotFoundException)
        {
            return [];
        }
    }

    private static Type Definition(Type type) => type.IsGenericType ? type.GetGenericTypeDefinition() : type;

    private static Type Outermost(Type type)
    {
        while (type.DeclaringType != null)
        {
            type = type.DeclaringType;
        }

        return type;
    }

    private static bool IsPublic(MemberInfo member) => member switch
    {
        MethodBase method => method.IsPublic,
        FieldInfo field => field.IsPublic,
        PropertyInfo property => property.GetMethod?.IsPublic == true || property.SetMethod?.IsPublic == true,
        EventInfo handled => handled.AddMethod?.IsPublic == true,
        Type type => type.IsVisible,
        _ => false
    };

    private static string Display(MemberInfo member) => member is MethodBase method
        ? $"{member.DeclaringType?.FullName}.{member.Name}({string.Join(", ", method.GetParameters().Select(p => p.ParameterType.Name))})"
        : $"{member.DeclaringType?.FullName}.{member.Name}";

    private static string Names(IEnumerable<Assembly> assemblies)
        => string.Join(", ", assemblies.Select(a => a.GetName().Name).Order(StringComparer.Ordinal)) is { Length: > 0 } names ? names : "none";

    private static string Hint(ICapability owner, ICapability capability)
        => owner == capability ? "what is its own it offers, it does not claim" : "a capability claims only what every lambda is handed";

    private static void Claim(Dictionary<string, string> claimed, string what, ICapability capability, List<string> problems)
    {
        var key = "claim " + what;

        if (claimed.TryGetValue(key, out var owner) && owner != capability.Id)
        {
            problems.Add($"the {what} is claimed by the capability '{owner}' already");
            return;
        }

        claimed[key] = capability.Id;
    }

    #endregion

}
