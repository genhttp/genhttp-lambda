namespace GenHTTP.Lambda.Services.Deployment.Compilation;

/// <summary>
/// How the code of a lambda reaches something: what it does with a member, or
/// where a type turns up.
/// </summary>
/// <remarks>
/// What is reached implicitly - the enumerator behind <c>foreach</c>, the
/// awaiter behind <c>await</c>, the <c>Dispose</c> behind <c>using</c> - is
/// told apart from what is written, so a rule about waiting refuses
/// <c>.GetAwaiter().GetResult()</c> without refusing every <c>await</c>.
/// </remarks>
internal enum ReachKind
{

    /// <summary>A method called, or a constructor that makes an object.</summary>
    Invoked,

    /// <summary>A method or constructor the compiler calls on the code's behalf: an enumerator, an awaiter, <c>Dispose</c>, <c>Deconstruct</c>.</summary>
    Implicit,

    /// <summary>A method named without being called: a method group, a delegate made of it.</summary>
    Referenced,

    /// <summary>A property, field or indexer read.</summary>
    Read,

    /// <summary>A property, field or indexer written, or handed on by reference.</summary>
    Written,

    /// <summary>An event subscribed to or unsubscribed from.</summary>
    Subscribed,

    /// <summary>A user-defined operator or conversion the compiler calls.</summary>
    Operator,

    /// <summary>The type an expression has: what a call returns, what is converted to.</summary>
    Result,

    /// <summary>A value converted to another type - the reach is the type converted to, its receiver the type converted from.</summary>
    Converted,

    /// <summary>A member the author declares on a type of their own - the reach is its type.</summary>
    Kept,

    /// <summary>A type named or declared: <c>typeof</c>, a cast, a pattern, a local, a catch, a base type, an attribute.</summary>
    Type,

    /// <summary>A type made a <see cref="System.Type"/> of by <c>typeof</c>, from which reflection - a serializer given it - makes and fills values.</summary>
    Described,

    /// <summary>Bound at run time (<c>dynamic</c>): what it reaches cannot be told.</summary>
    Dynamic,

    /// <summary>A construct the compiler bound to nothing the guard can classify.</summary>
    Unclassified

}
