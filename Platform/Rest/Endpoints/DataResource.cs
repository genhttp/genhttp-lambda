using GenHTTP.Api.Content.Documentation;
using GenHTTP.Api.Protocol;

using GenHTTP.Lambda.Rest.Model;
using GenHTTP.Lambda.Services.Data;
using GenHTTP.Lambda.Rest.Infrastructure;

using GenHTTP.Modules.Reflection;
using GenHTTP.Modules.Webservices;

namespace GenHTTP.Lambda.Rest;

/// <remarks>
/// Switching them on and off is a capability's (<see cref="CapabilityResource"/>):
/// whether a lambda may keep a kind of data is decided like whether it may use
/// anything else.
/// </remarks>
[Tag(ApiDocumentation.Data)]
[Summary("What a lambda keeps: which kinds of data it has, and how full they are.")]
[Remarks("""
         A version is the program and is replaced by the next one. Data is what the program keeps, shared by every version
         and left alone by deploying, rolling back and merging. Each kind is a capability that keeps data:

         - `database`: a database of its own, which the code reaches with `Database.GetConnectionAsync()`. Off until it is switched
           on. Its tables are under `…/database`.
         - `workspace`: files the code reads and writes. On unless its owner switched it off. They are under `…/files`.
         - `secrets`: API keys and passwords the code reads with `Secret.ReadAsync("NAME")`, which nobody else can read. Off
           until they are switched on. Their names are under `…/secrets`.
         - any the installation adds that keeps data.

         A kind is switched on with `PUT …/capabilities/{capability}` before the lambda can use it, and the lambda can use it from its
         next request on, without being deployed again. **Switching a kind off deletes everything it held** (`DELETE
         …/capabilities/{capability}`), the copies of the lambda's features included, and cannot be undone. Code that uses a kind
         while it is off fails with an exception that says so.

         The database and the workspace share one allowance, the data allowance of the lambda's tier.
         """)]
[Response(ResponseStatus.NotFound, ApiDocumentation.NoLambda, Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
public sealed class DataResource(IDataService data)
{

    [ResourceMethod("lambdas/:privateKey/data")]
    [Summary("Lists the kinds of data")]
    [return: Summary("Every kind of data")]
    public async ValueTask<List<DataStoreResponse>> List([Summary(ApiDocumentation.PrivateKey)] string privateKey)
        => [.. (await data.ListAsync(privateKey)).Select(DataStoreResponse.Of)];

    [ResourceMethod("lambdas/:privateKey/data/:kind")]
    [Summary("Reads one kind of data")]
    [Response(ResponseStatus.NotFound, "No lambda has this editor key, or there is no such kind of data.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [return: Summary("The kind of data")]
    public async ValueTask<DataStoreResponse> Get([Summary(ApiDocumentation.PrivateKey)] string privateKey,
                                                  [Summary("Which kind: `database`, `workspace`, `secrets`, or a capability keeping data the installation adds")] string kind)
        => DataStoreResponse.Of(await data.GetAsync(privateKey, kind));

}
