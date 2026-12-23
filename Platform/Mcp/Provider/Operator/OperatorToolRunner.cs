using System.Text.Json;

using GenHTTP.Api.Protocol;

using GenHTTP.Lambda.Infrastructure;
using GenHTTP.Lambda.Services.Agents;
using GenHTTP.Lambda.Services.Meta;

using GenHTTP.Modules.Mcp;

namespace GenHTTP.Lambda.Mcp;

/// <summary>
/// Runs a tool of the operator's: a refusal of the platform's becomes an
/// answer that says why, and a call of the panel's assistant becomes a step of
/// its run.
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="LambdaException"/> is what every service throws where it will
/// not do what it was asked, with a message written for whoever asked. An
/// agent that is told why can do better on its next call; one whose call
/// failed with an internal error cannot. Anything else is a fault of the
/// platform's, and stays one.
/// </para>
/// <para>
/// The steps are what an operator follows a run by and checks it against
/// afterwards, so they are recorded here - from the call as it came in, with
/// the lambda it names - rather than told by the agent, exactly as
/// <see cref="McpToolRunner"/> does it for the tools of a lambda. A call with
/// the admin token, from an agent of the operator's own, records none.
/// </para>
/// </remarks>
internal sealed class OperatorToolRunner(IAgentJournal journal)
{

    /// <param name="request">The call, which says whose it is</param>
    /// <param name="step">What the call is, as a step</param>
    /// <param name="work">What it does</param>
    /// <param name="lambdaOf">The lambda it turns out to be about, where the call does not name one; asked for a run only</param>
    public async ValueTask<object> RunAsync(IRequest request, AgentStep step, Func<ValueTask<object>> work, Func<ValueTask<string?>>? lambdaOf = null)
    {
        var author = AgentCallerConcern.Of(request);

        if (author != null && lambdaOf != null)
        {
            step = step with { Lambda = await lambdaOf() };
        }

        var number = await journal.BeginAsync(author, step);

        using var stepping = journal.Step();

        object answer;

        try
        {
            answer = await work();
        }
        catch (LambdaException e)
        {
            answer = ToolResult.Error(e.Message);
        }
        catch
        {
            await journal.CompleteAsync(author, number, RunSteps.Problem(step, "The platform failed to do this."));
            throw;
        }

        if (author != null)
        {
            await journal.CompleteAsync(author, number, answer is ToolResult { IsError: true } failed ? RunSteps.Problem(step, ReasonOf(failed)) : RunSteps.Done(step));
        }

        return answer;
    }

    /// <summary>
    /// Why a tool did not do what it was asked, in a line: its message, or the
    /// first thing the compiler said.
    /// </summary>
    private static string ReasonOf(ToolResult failed)
    {
        if (failed.Content.OfType<TextContent>().FirstOrDefault() is { Text.Length: > 0 } said)
        {
            return said.Text;
        }

        if (failed.Structured is { } answer
            && JsonSerializer.SerializeToElement(answer, McpToolRunner.AnswerFormat).TryGetProperty("diagnostics", out var diagnostics)
            && diagnostics.ValueKind == JsonValueKind.Array && diagnostics.EnumerateArray().FirstOrDefault() is { ValueKind: JsonValueKind.Object } first
            && first.TryGetProperty("message", out var message))
        {
            return message.GetString() ?? "It did not compile.";
        }

        return "It did not work.";
    }

}
