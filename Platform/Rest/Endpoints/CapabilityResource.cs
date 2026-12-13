using GenHTTP.Api.Content.Documentation;
using GenHTTP.Api.Protocol;

using GenHTTP.Lambda.Infrastructure;
using GenHTTP.Lambda.Rest.Infrastructure;
using GenHTTP.Lambda.Rest.Model;
using GenHTTP.Lambda.Services.Agents;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Capabilities.Model;
using GenHTTP.Lambda.Services.Features;
using GenHTTP.Lambda.Services.Meta;

using GenHTTP.Modules.Reflection;
using GenHTTP.Modules.Webservices;

using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Rest;

/// <remarks>
/// Whether a lambda may use a capability is the operator's to decide - for
/// connectivity in <see cref="AdminConnectivityResource"/>, so far; here its
/// owner reads, switches on and asks. What the capabilities are is read
/// without a key, since agents are told of them before there is a lambda.
/// </remarks>
[Tag(ApiDocumentation.Capabilities)]
[Summary("What a lambda may use beyond its code - its data and connecting to other servers among it - and asking the operator for it.")]
[Remarks("""
         A capability is something a lambda may use beyond its own code: `database`, `workspace` and `secrets`, which keep data;
         `connectivity`, connecting to other servers from its code; and any the installation adds. Each tier allows each one
         (`Allow`), lets its owner ask the operator (`Ask`) or does not offer it (`Deny`), and the operator may decide otherwise for
         a single lambda. Code that uses a capability the lambda may not use does not compile: `LAMBDA0004` names it, and
         `LAMBDA0003` stands for connecting.

         A capability that keeps data is switched on before the lambda can use it, and from its next request on, without a deploy.
         **Switching one off deletes everything it held**, the copies of the lambda's features included, and cannot be undone - so
         it is the owner's alone. Taking away whether a lambda may use one never deletes: what it kept stays, which its owner can
         still read, export and delete.

         Where its tier asks, the owner asks the operator, saying what it is for as its `requestHint` asks; the operator decides,
         and the decision takes effect from the next request.
         """)]
public sealed class CapabilityResource(ICapabilityService capabilities, ILambdaCatalog catalog, ILambdaLookup meta, IFeatureService features,
                                       ILogger<CapabilityResource> logger)
{

    #region Offered

    [ResourceMethod("capabilities")]
    [Summary("Lists the capabilities offered here")]
    [Remarks("Every capability some tier lets its lambdas use or ask for, with what each tier allows of it. Needs no key.")]
    [return: Summary("The capabilities, the platform's own first")]
    public List<CapabilityResponse> List()
        => [.. capabilities.Offered.Select(CapabilityResponse.Of)];

    [ResourceMethod("capabilities/:capability")]
    [Summary("Reads what a capability offers")]
    [Remarks("What it is, what each tier allows of it and - in `guide` - what it offers and how a lambda uses it, in Markdown. Needs no key: read before asking for it, to tell whether it fits and what to say.")]
    [Response(ResponseStatus.NotFound, "There is no capability of this id.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [return: Summary("The capability, with its guide")]
    public CapabilityResponse Read([Summary(ApiDocumentation.Capability)] string capability, IRequest request)
        => CapabilityResponse.Of(capabilities.Read(capability, RequestOrigin.Of(request)));

    #endregion

    #region Lambda

    [ResourceMethod("lambdas/:privateKey/capabilities")]
    [Summary("Lists where each capability stands for a lambda")]
    [Remarks("Every capability offered here, and one offered nowhere that the lambda has anyway - allowed, asked for or holding data from before. `uses` says whether the code of its newest version uses each.")]
    [Response(ResponseStatus.NotFound, ApiDocumentation.NoLambda, Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [return: Summary("Where each capability stands")]
    public async ValueTask<List<LambdaCapabilityResponse>> Describe([Summary(ApiDocumentation.PrivateKey)] string privateKey)
    {
        var lambda = await catalog.RequireAsync(privateKey);

        return [.. (await capabilities.DescribeAsync(privateKey, version: lambda.LatestVersion)).Select(LambdaCapabilityResponse.Of)];
    }

    [ResourceMethod("lambdas/:privateKey/features/:feature/capabilities")]
    [Summary("Lists where each capability stands for a feature")]
    [Remarks("As for the lambda, which decides what the feature may use; what those keeping data hold is the feature's copy, and `uses` is about the feature's code.")]
    [Response(ResponseStatus.NotFound, "No lambda has this editor key, or it has no such feature.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [return: Summary("Where each capability stands")]
    public async ValueTask<List<LambdaCapabilityResponse>> DescribeFeature([Summary(ApiDocumentation.PrivateKey)] string privateKey,
                                                                          [Summary(ApiDocumentation.Feature)] string feature)
    {
        var content = await features.GetAsync(privateKey, feature);

        return [.. (await capabilities.DescribeAsync(privateKey, content.Feature.Key, files: content.Files)).Select(LambdaCapabilityResponse.Of)];
    }

    [ResourceMethod(Method.Put, "lambdas/:privateKey/capabilities/:capability")]
    [Summary("Switches a capability on")]
    [Remarks("""
             For a capability that keeps data, which the lambda may use. Nothing happens if it is on already, or keeps no data - one
             like `connectivity` is used as soon as the lambda may. It can be used from the lambda's next request on, without being
             deployed again.

             The database is made empty, and the lambda is started again on its next request, so what it does as it starts - applying
             its migrations - runs against it. The secrets start empty: their values are entered with `PUT …/secrets/{name}`.
             """)]
    [Response(ResponseStatus.NotFound, "No lambda has this editor key, or there is no such capability.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.Forbidden, "The lambda may not use it - the message says what it would take - or it is a demo, or blocked.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [return: Summary("Where it stands afterwards")]
    public async ValueTask<LambdaCapabilityResponse> Enable([Summary(ApiDocumentation.PrivateKey)] string privateKey,
                                                            [Summary(ApiDocumentation.Capability)] string capability, IRequest call)
    {
        var standing = await capabilities.EnableAsync(privateKey, capability, AgentCallerConcern.Of(call));

        logger.LogInformation("Enabled capability {Capability} of lambda {Lambda}", standing.Capability, await meta.PublicKeyOfAsync(privateKey));

        return LambdaCapabilityResponse.Of(standing);
    }

    [ResourceMethod(Method.Delete, "lambdas/:privateKey/capabilities/:capability")]
    [Summary("Switches a capability off and deletes what it held")]
    [Remarks("""
             **This cannot be undone.** Everything it held is deleted, the copies of the lambda's features included. From its next
             request on, code that uses it fails with an exception that says it is off. `uses` in `GET …/capabilities` says whether the
             code uses it, before switching it off. Nothing happens if it is off already. Allowed whether or not the lambda may still
             use it: what it kept is its owner's to delete. Only the owner does this - a run of the installation's agent is refused.
             """)]
    [Response(ResponseStatus.NotFound, "No lambda has this editor key, or there is no such capability.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.Conflict, "It keeps no data, so there is nothing to switch off.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.Forbidden, ApiDocumentation.Demo + " Or it is blocked, or the caller is a run of the installation's agent.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [return: Summary("Where it stands afterwards, switched off and empty")]
    public async ValueTask<LambdaCapabilityResponse> Disable([Summary(ApiDocumentation.PrivateKey)] string privateKey,
                                                             [Summary(ApiDocumentation.Capability)] string capability, IRequest call)
    {
        AgentRequests.OwnersOnly(call, "switch a capability off, which deletes what it held");

        var standing = await capabilities.DisableAsync(privateKey, capability);

        logger.LogInformation("Disabled and deleted capability {Capability} of lambda {Lambda}", standing.Capability, await meta.PublicKeyOfAsync(privateKey));

        return LambdaCapabilityResponse.Of(standing);
    }

    [ResourceMethod(Method.Put, "lambdas/:privateKey/capabilities/:capability/request")]
    [Summary("Asks the operator for a capability")]
    [Remarks("""
             For a capability the lambda's tier lets its owner ask for (`Requestable`). The request waits for the operator of the
             installation, who reads what it is for and allows or declines it - the answer says where it stands, and `note` what they
             said. Asked again while it waits, the purpose is replaced and it keeps its place; asked again after it was declined, it
             waits anew. Nothing is asked for one the lambda may use already, and the answer says so.

             Say what it is for, as the capability's `requestHint` asks. For connectivity: the addresses or services, and what the lambda
             does with them - a lambda that passes on whatever it is asked to fetch, a proxy, is the kind of thing it is there to keep off
             the server.
             """)]
    [Response(ResponseStatus.BadRequest, "No purpose was given.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.NotFound, "No lambda has this editor key, or there is no such capability.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.Forbidden, "Its tier does not offer it, so it cannot be asked for. Or it is a demo, or blocked.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [return: Summary("Where it stands afterwards")]
    public async ValueTask<LambdaCapabilityResponse> Request([Summary(ApiDocumentation.PrivateKey)] string privateKey,
                                                             [Summary(ApiDocumentation.Capability)] string capability, CapabilityRequest request, IRequest call)
    {
        var standing = await capabilities.RequestAsync(privateKey, capability, request.Purpose, AgentCallerConcern.Of(call));

        logger.LogInformation("Requested capability {Capability} for lambda {Lambda} state {State}", standing.Capability, await meta.PublicKeyOfAsync(privateKey),
                              CapabilityStateNames.Name(standing.State));

        return LambdaCapabilityResponse.Of(standing);
    }

    [ResourceMethod(Method.Delete, "lambdas/:privateKey/capabilities/:capability/request")]
    [Summary("Takes a request back, or gives up a capability")]
    [Remarks("""
             Takes back a request that waits, or gives up what the operator allowed - from the next request on, code that uses it is
             refused as it compiles, and a version online that does stops working - unless its tier allows it anyway. What it kept is
             not deleted. Nothing happens when nothing was asked, or it was declined. Only the owner does this - a run of the
             installation's agent is refused.
             """)]
    [Response(ResponseStatus.NotFound, "No lambda has this editor key, or there is no such capability.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.Forbidden, ApiDocumentation.Demo + " Or it is blocked, or the caller is a run of the installation's agent.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [return: Summary("Where it stands afterwards")]
    public async ValueTask<LambdaCapabilityResponse> Withdraw([Summary(ApiDocumentation.PrivateKey)] string privateKey,
                                                              [Summary(ApiDocumentation.Capability)] string capability, IRequest call)
    {
        AgentRequests.OwnersOnly(call, "take a request for a capability back, or give one up");

        var standing = await capabilities.WithdrawAsync(privateKey, capability);

        logger.LogInformation("Withdrew capability {Capability} of lambda {Lambda}", standing.Capability, await meta.PublicKeyOfAsync(privateKey));

        return LambdaCapabilityResponse.Of(standing);
    }

    #endregion

}
