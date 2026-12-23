using GenHTTP.Api.Content;
using GenHTTP.Api.Content.Documentation;
using GenHTTP.Api.Protocol;

using GenHTTP.Lambda.Rest.Infrastructure;
using GenHTTP.Lambda.Rest.Model;
using GenHTTP.Lambda.Services.Agents;

using GenHTTP.Modules.Reflection;
using GenHTTP.Modules.Webservices;

using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Rest;

/// <summary>
/// The assistant of the administration panel, at <c>/admin/assistant</c>
/// behind the admin token.
/// </summary>
/// <remarks>
/// The panel's alone: an agent of the operator's own has the operator's tools
/// already and needs no other agent to use them, so there is no tool for any
/// of this. A run of the assistant itself does not get here either, whose
/// credential opens the operator's MCP endpoint and nothing of the API's
/// operator routes.
/// </remarks>
[Tag(ApiDocumentation.Assistant)]
[Summary("The installation's agent, working for whoever operates it: conversations in which it looks into things and does them.")]
[Remarks("""
         There where the installation's agent takes runs for the operator (`assistant` of `GET /admin/agent`), whether or not it
         builds apps for anybody; everything here is answered with 404 otherwise. The assistant uses the operator's MCP endpoint
         and the tools of the lambdas, and what it did is read from the platform's records of its calls. What it runs on and what
         it may take is set with `PUT /admin/agent`. A conversation is kept as long as every run of the agent is.
         """)]
public sealed class AssistantResource(IAssistantService assistant, ILogger<AssistantResource> logger)
{

    #region What there is

    [ResourceMethod]
    [Summary("Reads what the assistant takes and does")]
    [Response(ResponseStatus.NotFound, "This installation has no assistant.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [return: Summary("The files a message may come with, how long it may be, and whether the assistant asks back")]
    public AssistantOffer Get() => assistant.Offer();

    #endregion

    #region Conversations

    [ResourceMethod("conversations")]
    [Summary("Lists the conversations")]
    [Response(ResponseStatus.NotFound, "This installation has no assistant.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [return: Summary("The conversations, the one written in last first")]
    public async ValueTask<IReadOnlyList<AssistantConversationListing>> List([Summary("How many, at most 100")] int? take = null)
        => await assistant.ListAsync(Math.Clamp(take ?? 30, 1, 100));

    [ResourceMethod(Method.Post, "conversations")]
    [Summary("Begins a conversation")]
    [Remarks("""
             The run waits for its turn ahead of every build and goes on in the background: `GET
             /admin/assistant/conversations/{id}/events` pushes how it is getting on. The message is logged in full, as every
             prompt is.
             """)]
    [Response(ResponseStatus.Accepted, "The message was taken on.")]
    [Response(ResponseStatus.BadRequest, "The message says nothing or is too long, or a file is not there any more.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.NotFound, "This installation has no assistant.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.ServiceUnavailable, "The agent is not answering, or too busy to take another.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    public ValueTask<Result<AssistantStarted>> Begin(AssistantRequest body) => AskAsync(null, body);

    [ResourceMethod("conversations/:id")]
    [Summary("Reads a conversation")]
    [Response(ResponseStatus.NotFound, "There is no such conversation, any more - or no assistant.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [return: Summary("Its messages with what came of each: the steps, what was changed of which lambda, the answer")]
    public async ValueTask<AssistantConversation> Read([Summary(Conversation)] string id) => await assistant.ReadAsync(id);

    [ResourceMethod(Method.Post, "conversations/:id")]
    [Summary("Writes the next message of a conversation")]
    [Remarks("Where the last run ended with a question (`asked`), this is the answer. Without a prompt, what stopped before it was done is tried again.")]
    [Response(ResponseStatus.Accepted, "The message was taken on.")]
    [Response(ResponseStatus.BadRequest, "The message says nothing or is too long, or a file is not there any more.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.NotFound, "There is no such conversation, any more - or no assistant.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.Conflict, "The assistant is still at work in this conversation.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.ServiceUnavailable, "The agent is not answering, or too busy to take another.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    public ValueTask<Result<AssistantStarted>> Ask([Summary(Conversation)] string id, AssistantRequest body) => AskAsync(id, body);

    [ResourceMethod(Method.Post, "conversations/:id/stop")]
    [Summary("Stops the assistant")]
    [Remarks("""
             At once: from this answer on nothing the run still sends is taken, at any door, whether or not the agent system
             heard of it. What it did before stays done.
             """)]
    [Response(ResponseStatus.NotFound, "There is no such conversation, any more - or no assistant.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [return: Summary("The run that was stopped - or the last one, where none was under way")]
    public async ValueTask<AssistantRun> Stop([Summary(Conversation)] string id)
    {
        var run = await assistant.StopAsync(id);

        logger.LogInformation("Stopped operator run {Run} by operator", run.Id);

        return run;
    }

    [ResourceMethod("conversations/:id/events")]
    [Summary("Follows a conversation as it goes on")]
    [Remarks("""
             A stream of server-sent events: a `progress` event with the last run of the conversation as reading it answers, sent at
             once and again each time it changes, until it ended.
             """)]
    [Response(ResponseStatus.Ok, "The events", ContentType = "text/event-stream")]
    [Response(ResponseStatus.NotFound, "There is no such conversation, any more - or no assistant.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    public async ValueTask<IHandlerBuilder> Events([Summary(Conversation)] string id)
    {
        // refused as a read would be, before the stream starts
        await assistant.ReadAsync(id);

        return PushedStream.Of("progress", cancellation => assistant.FollowAsync(id, cancellation));
    }

    private const string Conversation = "The `id` of the conversation";

    private async ValueTask<Result<AssistantStarted>> AskAsync(string? id, AssistantRequest body)
    {
        var (conversation, run) = await assistant.AskAsync(id, body.Ask());

        // in full, as every prompt of the agent's - but for a key somebody pasted
        logger.LogInformation("Started operator run {Run} conversation {Conversation} options {Options} attachments {Attachments} prompt {Prompt}",
                              run.Id, conversation, BuildResource.OptionsOf(run.Options), body.Attachments?.Count ?? 0, KeyMask.Apply(run.Prompt));

        return new Result<AssistantStarted>(new AssistantStarted(conversation, run)).Status(ResponseStatus.Accepted);
    }

    #endregion

    #region Files

    [ResourceMethod(Method.Post, "files")]
    [Summary("Uploads a file for a message")]
    [Remarks("The body is the file as it is. Its name and kind go in the query. A file no message names is removed after an hour.")]
    [Response(ResponseStatus.Created, "The file was kept.")]
    [Response(ResponseStatus.BadRequest, "The file is empty.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.NotFound, "The assistant takes no files - or there is none.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.RequestEntityTooLarge, "The file is larger than the agent takes.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.UnsupportedMediaType, "The agent takes no files of this kind.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [return: Summary("The file, by the id a message names it by")]
    public async ValueTask<Result<RunFile>> Upload([Summary("What the file is called")] string? name,
                                                  [Summary("What kind of file it is, as a media type: `text/csv`")] string? type,
                                                  Stream body)
    {
        var policy = assistant.Offer().Attachments ?? throw new ProviderException(ResponseStatus.NotFound, "The agent of this installation takes no files.");

        return new Result<RunFile>(await assistant.AttachAsync(name, type, await RunFiles.ReceiveAsync(body, policy.MaxBytes))).Status(ResponseStatus.Created);
    }

    [ResourceMethod("files/:id")]
    [Summary("Reads a file of a conversation")]
    [Remarks("""
             One the assistant handed back, or one that was attached. Only here: `GET /attachments/{id}`, which asks for no token,
             does not answer with them. A picture is answered as what it is, everything else to be saved.
             """)]
    [Response(ResponseStatus.Ok, "The file", ContentType = "*/*")]
    [Response(ResponseStatus.NotFound, "There is no file of this id, any more.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    public async ValueTask<IResponse> File([Summary("The `id` of the file")] string id, IRequest request)
        => RunFiles.Serve(request, await assistant.ReadFileAsync(id) ?? throw new ProviderException(ResponseStatus.NotFound, "There is no such file any more."));

    #endregion

}
