using GenHTTP.Api.Content.Documentation;
using GenHTTP.Api.Protocol;

using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Infrastructure;
using GenHTTP.Lambda.Rest.Infrastructure;
using GenHTTP.Lambda.Rest.Model;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Census;
using GenHTTP.Lambda.Services.Hosting;
using GenHTTP.Lambda.Services.Meta;
using GenHTTP.Lambda.Services.Operator;

using GenHTTP.Modules.Reflection;
using GenHTTP.Modules.Webservices;

using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Rest;

/// <summary>
/// What lambdas may use beyond their code, for the operator: what each tier
/// allows of each capability, what lambdas asked for, and deciding it.
/// </summary>
/// <remarks>
/// A decision about one lambda comes before its tier's rule, either way, and
/// takes effect from its next request: it is built again under it. Nothing
/// here deletes data - switching a capability off is its owner's alone.
/// </remarks>
[Tag(ApiDocumentation.Administration)]
public sealed class AdminCapabilityResource(ICapabilityService capabilities, ICapabilityRules rules, ICensusService census, IOperatorLambdas details,
                                            ILambdaLookup lambdas, ILambdaAddresses addresses, ILogger<AdminCapabilityResource> logger)
{

    #region Tiers

    [ResourceMethod("capabilities")]
    [Summary("Lists every installed capability, with what each tier allows of it")]
    [Remarks("""
             The platform's own first - `database`, `workspace`, `secrets`, `connectivity` - then those the installation adds, each
             with what each tier allows of it while nothing was decided about a lambda, and how many lambdas have it and ask for it.
             One no tier offers is listed too: it is disabled, and agents and owners are not told about it.
             """)]
    [return: Summary("Every installed capability")]
    public async ValueTask<List<AdminCapability>> List()
    {
        var counted = (await census.CountAsync()).Capabilities ?? [];

        return [.. capabilities.Settings.Select(s => AdminCapability.Of(s, counted.FirstOrDefault(c => c.Id == s.Id)))];
    }

    [ResourceMethod(Method.Put, "capabilities/:capability")]
    [Summary("Sets what the tiers allow of a capability")]
    [Remarks("""
             `Allow` lets every lambda of the tier use it; `Ask` lets their owners ask, which the operator decides
             (`GET /admin/capabilities/requests`); `Deny` neither. A tier left out keeps its rule; `Ask` is refused for a tier
             whose lambdas have no owner who could ask - the system's and the demos'. What was decided about single lambdas stays
             as it was, and comes before the rule either way.

             It takes effect from the next request of each lambda: what it may no longer use, code that uses it stops compiling,
             and what it may use now compiles. Nothing a lambda kept is deleted - its owner can still read and delete it.
             Denied in every tier, a capability is disabled: agents and owners are no longer told about it.
             """)]
    [Response(ResponseStatus.BadRequest, "A tier or a rule that does not exist, or `Ask` where no owner could ask.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.NotFound, "There is no capability of this id.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [return: Summary("The capability afterwards")]
    public async ValueTask<AdminCapability> ChangeRules([Summary(ApiDocumentation.Capability)] string capability, AdminCapabilityRules body)
    {
        var wanted = new Dictionary<LambdaTier, CapabilityRule>();

        foreach (var (tier, rule) in body.Rules ?? [])
        {
            if (!LambdaTierNames.TryRead(tier, out var read))
            {
                throw LambdaException.Invalid($"There is no tier called '{tier}'.");
            }

            if (!CapabilityRuleNames.TryRead(rule, out var parsed))
            {
                throw LambdaException.Invalid($"A rule is Allow, Ask or Deny, not '{rule}'.");
            }

            wanted[read] = parsed;
        }

        var (saved, previous) = await rules.SaveAsync(capability, wanted);

        logger.CapabilityRulesChanged(previous, saved);

        var counted = (await census.CountAsync()).Capabilities ?? [];

        return AdminCapability.Of(capabilities.Settings.Single(s => s.Id == saved.Capability), counted.FirstOrDefault(c => c.Id == saved.Capability));
    }

    #endregion

    #region Requests

    [ResourceMethod("capabilities/requests")]
    [Summary("Lists the requests for capabilities, and what was decided")]
    [Remarks("""
             The lambdas whose owner - or an agent working for them - asked for a capability and waits for a decision, the longest
             waiting first, each with what they said it is for and whether the code uses it. Then what the operator decided about
             single lambdas - allowed or declined, asked for or not - the newest first, to be looked at again. A lambda whose tier
             allows a capability uses it without asking, and is not listed for it unless something was decided.
             """)]
    [return: Summary("What waits, and what was decided")]
    public async ValueTask<AdminCapabilityRequests> ListRequests([Summary("Only requests for this capability, by its id")] string? capability = null)
    {
        var listed = await capabilities.ListAsync(string.IsNullOrWhiteSpace(capability) ? null : capability);

        return new AdminCapabilityRequests([.. listed.Where(l => l.Grant.Status == CapabilityGrantStatus.Requested).Select(AdminCapabilityRequest.Of)],
                                           [.. listed.Where(l => l.Grant.Status != CapabilityGrantStatus.Requested).Select(AdminCapabilityRequest.Of)]);
    }

    [ResourceMethod(Method.Put, "lambdas/:publicKey/capabilities/:capability")]
    [Summary("Decides whether a lambda may use a capability")]
    [Remarks("""
             Allows it - asked for or not - or declines it, which takes back what was allowed, and what its tier allows as well: a
             decision about the lambda comes before its tier's rule. The note is shown to the owner as it is written, in the
             editor and as `note` of the capability (`GET /lambdas/{privateKey}/capabilities`); the owner may ask again after a
             decline. Allowing one that keeps data, `dataBytes` may give the lambda's data other room at once.

             It takes effect from the next request, without a deploy: the lambda and the previews of its features are built
             again under the decision. Taken back, code that uses it stops compiling, and the version online answers with an
             error until it is changed - but nothing it kept is deleted: its owner can still read and delete it.
             """)]
    [Response(ResponseStatus.BadRequest, "Room given declining, or less than 4096 bytes of it.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.Forbidden, "The lambda is a demo, which has what its tier allows, or it is blocked, of which nothing changes but its block.",
              Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.Conflict, "Declining, where nothing was asked for and nothing is allowed.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.NotFound, "No lambda has this public key, or there is no capability of this id.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [return: Summary("The lambda afterwards")]
    public async ValueTask<AdminLambdaDetail> Decide([Summary("The public key of the lambda")] string publicKey, [Summary(ApiDocumentation.Capability)] string capability,
                                                     CapabilityDecision body, IRequest request)
    {
        var privateKey = await lambdas.RequirePrivateKeyAsync(publicKey);

        var decided = await capabilities.DecideAsync(privateKey, capability, body.Allow, body.Note, body.DataBytes);

        logger.CapabilityDecided(publicKey, decided.Capability, body.Allow);

        if (body.DataBytes is { } bytes)
        {
            logger.DataLimitChanged(publicKey, bytes);
        }

        return AdminLambdaDetail.Of(await details.ReadAsync(privateKey, request.Client.Address), addresses);
    }

    #endregion

}
