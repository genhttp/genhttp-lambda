namespace GenHTTP.Lambda.Api.Capabilities;

/// <summary>
/// The member the code of a lambda reaches a capability by - <c>Database</c>,
/// <c>Orders</c> - and the contract it is typed as.
/// </summary>
/// <remarks>
/// Generated for each lambda that may use the capability, beside
/// <c>Resources</c>, and set to what <see cref="ICapability.Bind"/> returns
/// as it starts. The contract is what the code compiles against on the
/// platform and in a project exported from the lambda alike, so it is an
/// interface in an assembly of its own - never one of the platform's or the
/// host's.
/// </remarks>
/// <param name="MemberName">What the code calls it, a C# identifier starting with a capital letter</param>
/// <param name="ContractType">The interface it is typed as, which what is bound implements</param>
public sealed record CapabilityBinding(string MemberName, Type ContractType);
