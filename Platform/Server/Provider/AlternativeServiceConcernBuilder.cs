using GenHTTP.Api.Content;

namespace GenHTTP.Lambda.Server;

public sealed class AlternativeServiceConcernBuilder : IConcernBuilder
{
    public IConcern Build(IHandler content) => new AlternativeServiceConcern(content);
}
