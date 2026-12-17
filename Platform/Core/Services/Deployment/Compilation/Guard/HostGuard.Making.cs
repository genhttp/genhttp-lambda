using Microsoft.CodeAnalysis;

namespace GenHTTP.Lambda.Services.Deployment.Compilation;

internal static partial class HostGuard
{

    #region Making and filling by reflection

    /// <summary>
    /// Types of the framework, each assessed, whose constructors keep what
    /// they are handed to themselves and use it as the class they take: a
    /// handler handed to an <c>HttpClient</c> is sent with, never filled or
    /// handed back.
    /// </summary>
    /// <remarks>
    /// An allow-list, since a parameter of the framework's says nothing of
    /// what becomes of a value: <c>DelegatingHandler</c> hands its inner
    /// handler back as <c>InnerHandler</c>, as the class it took, ready to be
    /// filled. Constructors only, since what a virtual method does with it is
    /// up to whoever overrides it.
    /// </remarks>
    internal static readonly HashSet<string> Keeping = new(StringComparer.Ordinal)
    {
        "System.Net.Http.HttpMessageInvoker",
        "System.Net.Http.HttpClient"
    };

    /// <summary>
    /// Interfaces and base types that may be held and assigned in ordinary code,
    /// but whose concrete implementations hold refused settable members - so
    /// reflection must never make or populate them, and converting a concrete
    /// implementation to one keeps the check on where that value is handed on.
    /// </summary>
    private static readonly Dictionary<string, string> Tainted = new(StringComparer.Ordinal)
    {
        ["Newtonsoft.Json.Serialization.IContractResolver"] = Reflection
    };

    /// <summary>
    /// What reflection may not make or fill of a type the code hands to it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A serializer called as <c>Deserialize&lt;SqliteConnection&gt;</c> or
    /// given <c>typeof(SqliteConnection)</c> makes a connection and sets its
    /// connection string - neither written by the code, both reached through
    /// it. So does <c>PopulateObject</c> given the lambda's connection as an
    /// object, a generic method with <c>new T()</c>, and GenHTTP binding the
    /// arguments of a handler's delegate from a request.
    /// </para>
    /// <para>
    /// What such code could make (the public constructors of a type) and fill
    /// (its public setters and fields) is judged as if it were written, to
    /// any depth: through the types of what it sets and makes - and reuses,
    /// where it fills - the arguments of generic types, the elements of
    /// arrays, and the lambda's own types, every member of which a serializer
    /// may set. A type it could only fill is one it is handed a value of - an
    /// abstract one included, since the value is whatever it is.
    /// </para>
    /// <para>
    /// The guard cannot tell a deserializer from any other generic method, nor
    /// see what a value turns out to be once it is converted. So the
    /// arguments of every generic method count - and of every member of a
    /// generic type of the lambda's own - and a value converted to a type
    /// that shows nothing of what could be filled of it - an object, an
    /// interface, a base class - is judged for that where it is converted. A delegate's type arguments are
    /// what it takes and returns, and nothing reflection makes of it.
    /// </para>
    /// </remarks>
    private sealed class Making(Microsoft.CodeAnalysis.Compilation compilation)
    {

        /// <summary>
        /// How many types one walk may look at before the guard gives up on
        /// telling what it reaches, and refuses.
        /// </summary>
        private const int Limit = 5000;

        private readonly Dictionary<(ITypeSymbol Type, bool Existing), (ISymbol What, string Reason)?> _judged = new(new Comparer());

        private readonly INamedTypeSymbol? _connection = compilation.GetTypeByMetadataName("System.Data.Common.DbConnection");

        /// <summary>
        /// Whether the type is one the lambda declares.
        /// </summary>
        internal bool Declares(INamedTypeSymbol type) => IsOwn(compilation, type);

        /// <summary>
        /// What may not be made or filled of new values of the type, as a
        /// deserializer makes them.
        /// </summary>
        internal (ISymbol What, string Reason)? Made(ITypeSymbol type) => Walk(type, existing: false);

        /// <summary>
        /// What may not be filled of a value of the type that exists, as a
        /// serializer populates it.
        /// </summary>
        internal (ISymbol What, string Reason)? Filled(ITypeSymbol type) => Walk(type, existing: true);

        /// <summary>
        /// What may not be made or filled of values of the type, new or handed on.
        /// </summary>
        internal (ISymbol What, string Reason)? Either(ITypeSymbol type) => Made(type) ?? Filled(type);

        private (ISymbol What, string Reason)? Walk(ITypeSymbol root, bool existing)
        {
            if (_judged.TryGetValue((root, existing), out var known))
            {
                return known;
            }

            var seen = new HashSet<(ITypeSymbol Type, bool Existing)>(new Comparer()) { (root, existing) };

            var queue = new Queue<(ITypeSymbol Type, bool Existing)>();

            queue.Enqueue((root, existing));

            (ISymbol What, string Reason)? found = null;

            while (found == null && queue.Count > 0)
            {
                if (seen.Count > Limit)
                {
                    found = (root, Unclassified);
                    break;
                }

                var (type, filled) = queue.Dequeue();

                found = Look(type, filled, Next);
            }

            _judged[(root, existing)] = found;

            return found;

            void Next(ITypeSymbol type, bool filled)
            {
                if (seen.Add((type, filled)))
                {
                    queue.Enqueue((type, filled));
                }
            }
        }

        private (ISymbol What, string Reason)? Look(ITypeSymbol type, bool existing, Action<ITypeSymbol, bool> next)
        {
            switch (type)
            {
                case IArrayTypeSymbol array:
                    next(array.ElementType, false);

                    // PopulateObject on an array populates the elements it already holds
                    if (existing)
                    {
                        next(array.ElementType, true);
                    }

                    return null;

                case INamedTypeSymbol { TypeKind: TypeKind.Error }:
                    return null;

                // what a delegate takes and returns is not made by whoever holds it,
                // and an enum has no members to fill - both are still refused where
                // the type itself is (TypeNameHandling set from JSON as an integer)
                case INamedTypeSymbol { TypeKind: TypeKind.Delegate or TypeKind.Enum } named:
                    return Refused(compilation, named, anywhere: false) is { } refused ? (named, refused) : null;

                case INamedTypeSymbol named:
                    return Look(named, existing, next);

                // a type parameter is judged where it is given, a pointer where it is named
                default:
                    return null;
            }
        }

        private (ISymbol What, string Reason)? Look(INamedTypeSymbol type, bool existing, Action<ITypeSymbol, bool> next)
        {
            foreach (var argument in type.TypeArguments)
            {
                next(argument, false);

                // PopulateObject on a collection (List<DbConnection>) populates what it holds
                if (existing)
                {
                    next(argument, true);
                }
            }

            if (IsOwn(compilation, type))
            {
                Own(type, next);
                return null;
            }

            // refused types - abstract ones and interfaces included (XmlResolver,
            // IServiceProvider), and existing values being populated - never slip past
            if (Refused(compilation, type, anywhere: false) is { } refused)
            {
                return (type, refused);
            }

            if (Tainted.TryGetValue(FullName(type.OriginalDefinition), out var tainted))
            {
                return (type, tainted);
            }

            var made = !existing && type is { IsAbstract: false, IsStatic: false, TypeKind: TypeKind.Class or TypeKind.Struct };

            if (made)
            {
                if (IsConnection(type))
                {
                    return (type, Database);
                }

                foreach (var constructor in type.InstanceConstructors)
                {
                    if (constructor.DeclaredAccessibility != Accessibility.Public)
                    {
                        continue;
                    }

                    if (Member(compilation, constructor, ReachKind.Invoked, type) is { } why)
                    {
                        return (constructor, why);
                    }

                    foreach (var parameter in constructor.Parameters)
                    {
                        next(parameter.Type, false);
                    }
                }
            }

            if (made || existing)
            {
                foreach (var (member, holds) in Settable(type))
                {
                    if (Member(compilation, member, ReachKind.Written, type) is { } why)
                    {
                        return (member, why);
                    }

                    next(holds, false);

                    // a serializer reuses what a value it fills already holds
                    if (existing)
                    {
                        next(holds, true);
                    }
                }
            }

            return null;
        }

        /// <summary>
        /// The lambda's own type: whatever a serializer may set of it - its
        /// public properties and fields, and those the author marked to be set
        /// - and what it is made with, a serializer or a framework calling its
        /// public methods with what it made of a request.
        /// </summary>
        /// <remarks>
        /// A serializer sets what is not public only where it is told to, by an
        /// attribute on the member or on the type (<c>[JsonInclude]</c>,
        /// <c>[DataContract]</c>, <c>[Serializable]</c>), so a service keeping
        /// its connection in a private field is not taken for one handing it
        /// out. What a property without a setter or a read-only field holds is
        /// filled where it is, as a serializer reuses it. The scaffolding is
        /// the platform's: nobody marks its members.
        /// </remarks>
        private static void Own(INamedTypeSymbol type, Action<ITypeSymbol, bool> next)
        {
            if (CodeReach.IsGenerated(type))
            {
                return;
            }

            var marked = type.GetAttributes().Length > 0;

            foreach (var member in type.GetMembers())
            {
                if (!marked && member.DeclaredAccessibility != Accessibility.Public && member.GetAttributes().Length == 0)
                {
                    continue;
                }

                switch (member)
                {
                    case IPropertySymbol { IsStatic: false, IsIndexer: false } property:
                        next(property.Type, property.SetMethod == null);
                        break;

                    case IFieldSymbol { IsStatic: false, IsConst: false, IsImplicitlyDeclared: false } field:
                        next(field.Type, field.IsReadOnly);
                        break;

                    case IMethodSymbol { MethodKind: MethodKind.Constructor or MethodKind.Ordinary, DeclaredAccessibility: Accessibility.Public } method:
                        foreach (var parameter in method.Parameters)
                        {
                            next(parameter.Type, false);
                        }
                        break;
                }
            }

            if (type.BaseType is { SpecialType: not (SpecialType.System_Object or SpecialType.System_ValueType) } inherited)
            {
                next(inherited, true);
            }
        }

        /// <summary>
        /// The public properties and fields of a value of the type that a
        /// serializer sets, with the type of what each holds - the most
        /// derived of each, inherited ones and those of its interfaces included.
        /// </summary>
        private static IEnumerable<(ISymbol Member, ITypeSymbol Holds)> Settable(INamedTypeSymbol type)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);

            IEnumerable<INamedTypeSymbol> declaring = type.TypeKind == TypeKind.Interface ? type.AllInterfaces.Prepend(type) : Bases(type);

            foreach (var current in declaring)
            {
                foreach (var member in current.GetMembers())
                {
                    switch (member)
                    {
                        case IPropertySymbol { IsStatic: false, IsIndexer: false, DeclaredAccessibility: Accessibility.Public, SetMethod.DeclaredAccessibility: Accessibility.Public } property
                            when names.Add(property.Name):
                            yield return (property, property.Type);
                            break;

                        case IFieldSymbol { IsStatic: false, IsConst: false, IsReadOnly: false, DeclaredAccessibility: Accessibility.Public } field
                            when names.Add(field.Name):
                            yield return (field, field.Type);
                            break;
                    }
                }
            }

            static IEnumerable<INamedTypeSymbol> Bases(INamedTypeSymbol type)
            {
                for (var current = type; current != null; current = current.BaseType)
                {
                    yield return current;
                }
            }
        }

        private bool IsConnection(INamedTypeSymbol type)
        {
            for (var current = type.BaseType; current != null && _connection != null; current = current.BaseType)
            {
                if (SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, _connection))
                {
                    return true;
                }
            }

            return false;
        }

        private sealed class Comparer : IEqualityComparer<(ITypeSymbol Type, bool Existing)>
        {

            public bool Equals((ITypeSymbol Type, bool Existing) x, (ITypeSymbol Type, bool Existing) y)
                => x.Existing == y.Existing && SymbolEqualityComparer.IncludeNullability.Equals(x.Type, y.Type);

            public int GetHashCode((ITypeSymbol Type, bool Existing) value)
                => HashCode.Combine(SymbolEqualityComparer.IncludeNullability.GetHashCode(value.Type), value.Existing);

        }

    }

    /// <summary>
    /// What reflection may not make or fill of what the code hands it here:
    /// the arguments of a generic method, of a generic type of the lambda's,
    /// and of a framework's where they are made with <c>new T()</c>; the type
    /// <c>typeof</c> describes; a value converted to another type; and what a
    /// delegate takes, where it becomes a <see cref="Delegate"/> and is
    /// called with what a framework made of a request.
    /// </summary>
    private static (ISymbol What, string Reason, ITypeSymbol Through)? Handed(Reach reach, Making making)
    {
        switch (reach.Kind)
        {
            case ReachKind.Described when reach.Symbol is ITypeSymbol described:
                return Found(described, making.Made(described));

            // a value converted hides what it is from what fills it by what it
            // turns out to be - an object, an interface, a base class - where
            // what it is converted to shows nothing of it; one that still shows
            // it (a SqliteConnection as a DbConnection) is judged where it is
            // handed on
            case ReachKind.Converted when reach.Symbol is ITypeSymbol to && reach.Receiver is { } from:
                if (Found(from, making.Filled(from)) is { } filled && making.Filled(to) == null && !KeptToItself(reach, to))
                {
                    return filled;
                }

                if (to.SpecialType is SpecialType.System_Delegate or SpecialType.System_MulticastDelegate
                    && from is INamedTypeSymbol { DelegateInvokeMethod: { } invoke })
                {
                    foreach (var parameter in invoke.Parameters)
                    {
                        if (Found(parameter.Type, making.Made(parameter.Type)) is { } taken)
                        {
                            return taken;
                        }
                    }
                }

                return null;

            case ReachKind.Result or ReachKind.Converted or ReachKind.Kept or ReachKind.Type or ReachKind.Dynamic or ReachKind.Unclassified:
                return null;
        }

        // a generic method may make values of what it is called with, or fill
        // those it is handed
        if (reach.Symbol is IMethodSymbol { IsGenericMethod: true } generic)
        {
            foreach (var argument in generic.TypeArguments)
            {
                if (Found(argument, making.Either(argument)) is { } made)
                {
                    return made;
                }
            }
        }

        // and so may every member of a generic type of the lambda's own - a
        // framework's only behind new()
        for (var container = reach.Symbol?.ContainingType; container != null; container = container.ContainingType)
        {
            if (!container.IsGenericType)
            {
                continue;
            }

            var own = making.Declares(container);

            for (var i = 0; i < container.TypeParameters.Length; i++)
            {
                var argument = container.TypeArguments[i];

                var found = own ? making.Either(argument)
                          : container.TypeParameters[i].HasConstructorConstraint ? making.Made(argument)
                          : null;

                if (Found(argument, found) is { } handed)
                {
                    return handed;
                }
            }
        }

        return null;

        static (ISymbol What, string Reason, ITypeSymbol Through)? Found(ITypeSymbol through, (ISymbol What, string Reason)? found)
            => found is var (what, reason) ? (what, reason, through) : null;
    }

    /// <summary>
    /// Whether a value converted to a base class is handed, as it is
    /// converted, to a constructor of <see cref="Keeping"/> that takes that
    /// very class - a handler to <c>new HttpClient(handler)</c>.
    /// </summary>
    private static bool KeptToItself(Reach reach, ITypeSymbol to)
        => reach.Consumer is IParameterSymbol { ContainingSymbol: IMethodSymbol { MethodKind: MethodKind.Constructor } constructor } parameter
        && SymbolEqualityComparer.Default.Equals(parameter.Type, to)
        && Keeping.Contains(FullName(constructor.ContainingType.OriginalDefinition));

    #endregion

}
