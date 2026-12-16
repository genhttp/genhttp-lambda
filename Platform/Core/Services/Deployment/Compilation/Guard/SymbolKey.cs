using System.Reflection;
using System.Text;

using Microsoft.CodeAnalysis;

namespace GenHTTP.Lambda.Services.Deployment.Compilation;

/// <summary>
/// One spelling of a type or member for what .NET reflects and for what the
/// compiler resolved alike, so a capability's surface - <see cref="Type"/>s
/// and <see cref="MemberInfo"/>s - is matched against the code by identity.
/// </summary>
/// <remarks>
/// A type is its full name as metadata has it (<c>System.Net.Mail.SmtpClient</c>,
/// <c>Outer+Inner</c>, <c>List`1</c>), as <see cref="HostGuard"/> names
/// types; a member is its type's, its name (<c>.ctor</c> for a constructor),
/// and for a method the types of its parameters - so one overload is one
/// key. Generic members are keyed as declared, the parameters of a type
/// <c>!0</c> and of a method <c>!!0</c>; what the code reaches is normalized
/// to its definition before it is keyed.
/// </remarks>
internal static class SymbolKey
{

    #region Reflection

    internal static string Of(Type type) => Name(type.IsGenericType ? type.GetGenericTypeDefinition() : type);

    internal static string Of(MemberInfo member) => member switch
    {
        Type type => Of(type),
        MethodBase method => $"{Of(method.DeclaringType!)}::{method.Name}({string.Join(',', method.GetParameters().Select(p => Parameter(p.ParameterType)))})",
        _ => $"{Of(member.DeclaringType!)}::{member.Name}"
    };

    private static string Name(Type type) => type.FullName ?? $"{type.Namespace}.{type.Name}";

    private static string Parameter(Type type)
    {
        if (type.IsByRef)
        {
            return Parameter(type.GetElementType()!) + "&";
        }

        if (type.IsArray)
        {
            return $"{Parameter(type.GetElementType()!)}[{new string(',', type.GetArrayRank() - 1)}]";
        }

        if (type.IsPointer)
        {
            return Parameter(type.GetElementType()!) + "*";
        }

        if (type.IsGenericParameter)
        {
            return (type.DeclaringMethod != null ? "!!" : "!") + type.GenericParameterPosition;
        }

        if (type.IsGenericType)
        {
            return $"{Name(type.GetGenericTypeDefinition())}<{string.Join(',', type.GetGenericArguments().Select(Parameter))}>";
        }

        return Name(type);
    }

    #endregion

    #region Compiler

    internal static string Of(INamedTypeSymbol type) => HostGuard.FullName(type.OriginalDefinition);

    /// <summary>
    /// The key of a member as it is declared: an extension method as the
    /// static method it is, a generic one as its definition.
    /// </summary>
    internal static string? Of(ISymbol member)
    {
        var declared = member switch
        {
            IMethodSymbol method => (method.ReducedFrom ?? method).OriginalDefinition,
            _ => member.OriginalDefinition
        };

        if (declared.ContainingType is not { } owner)
        {
            return null;
        }

        if (declared is not IMethodSymbol invocable)
        {
            return $"{Of(owner)}::{declared.MetadataName}";
        }

        var parameters = new StringBuilder();

        foreach (var parameter in invocable.Parameters)
        {
            if (parameters.Length > 0)
            {
                parameters.Append(',');
            }

            parameters.Append(Parameter(parameter.Type));

            if (parameter.RefKind != RefKind.None)
            {
                parameters.Append('&');
            }
        }

        return $"{Of(owner)}::{invocable.MetadataName}({parameters})";
    }

    private static string Parameter(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => $"{Parameter(array.ElementType)}[{new string(',', array.Rank - 1)}]",
        IPointerTypeSymbol pointer => Parameter(pointer.PointedAtType) + "*",
        ITypeParameterSymbol parameter => (parameter.TypeParameterKind == TypeParameterKind.Method ? "!!" : "!") + parameter.Ordinal,
        INamedTypeSymbol { IsGenericType: true } named => $"{HostGuard.FullName(named.OriginalDefinition)}<{string.Join(',', named.TypeArguments.Select(Parameter))}>",
        INamedTypeSymbol named => HostGuard.FullName(named),
        _ => type.ToDisplayString()
    };

    #endregion

}
