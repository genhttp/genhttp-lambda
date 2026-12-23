using GenHTTP.Api.Content;

using GenHTTP.Lambda.Configuration;
using GenHTTP.Lambda.Infrastructure;

namespace GenHTTP.Lambda.Mcp;

/// <summary>
/// Puts <see cref="OperatorAccess"/> in front of the operator's tools.
/// </summary>
internal sealed class OperatorAccessBuilder(LambdaOptions options) : IConcernBuilder
{

    public IConcern Build(IHandler content) => new OperatorAccess(AdminAuthentication.Create(options).Build(content), content);

}
