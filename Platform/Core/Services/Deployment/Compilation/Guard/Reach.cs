using Microsoft.CodeAnalysis;

namespace GenHTTP.Lambda.Services.Deployment.Compilation;

/// <summary>
/// One thing the code of a lambda reaches, as the compiler resolved it.
/// </summary>
/// <param name="Symbol">What is reached: a member, or a type; nothing for what is <see cref="ReachKind.Dynamic"/> or <see cref="ReachKind.Unclassified"/></param>
/// <param name="Kind">How it is reached</param>
/// <param name="Location">Where, in the generated file - mapped onto what the author wrote by its line directives</param>
/// <param name="Receiver">
/// The type of what a member is reached on - read off, called on, disposed of, enumerated - where it is not the
/// type that declares the member: <c>typeof(X).Name</c> reaches <c>MemberInfo.Name</c> on a <c>Type</c>
/// </param>
/// <param name="Consumer">
/// For the type of an expression, the member it is used for right away - <c>request.Server.Running</c> reads
/// the server for its <c>Running</c> and nothing else; for a conversion of an argument, the parameter it is
/// handed to
/// </param>
internal sealed record Reach(ISymbol? Symbol, ReachKind Kind, Location Location, ITypeSymbol? Receiver = null, ISymbol? Consumer = null);
