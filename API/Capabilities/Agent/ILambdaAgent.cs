using System;
using System.Threading;
using System.Threading.Tasks;

namespace GenHTTP.Lambda.Capabilities.Agent;

/// <summary>
/// Built-in AI agent capability available to deployed lambdas as <c>Agent</c>
/// when granted by the tier or operator.
/// </summary>
/// <remarks>
/// All methods are asynchronous and safe to await on the platform's Ioxide
/// reactors. Model selection, effort, and maximum limits are governed centrally
/// by the installation operator rather than per call.
/// </remarks>
public interface ILambdaAgent
{

    /// <summary>
    /// Sends a prompt to the agent and returns its response elements.
    /// </summary>
    /// <param name="prompt">Task or visitor input (treated as untrusted data)</param>
    /// <param name="systemPrompt">Optional application instructions, kept strictly separate from <paramref name="prompt"/></param>
    /// <param name="cancellation">Cancels the queued or running task promptly</param>
    ValueTask<AgentResult> AskAsync(string prompt, string? systemPrompt = null, CancellationToken cancellation = default);

    /// <summary>
    /// Sends a prompt to the agent and deserializes its structured response into <typeparamref name="T"/>.
    /// </summary>
    /// <typeparam name="T">Plain C# record or DTO type describing the expected structured output</typeparam>
    /// <param name="prompt">Task or visitor input (treated as untrusted data)</param>
    /// <param name="systemPrompt">Optional application instructions, kept strictly separate from <paramref name="prompt"/></param>
    /// <param name="cancellation">Cancels the queued or running task promptly</param>
    ValueTask<AgentResult<T>> AskAsync<T>(string prompt, string? systemPrompt = null, CancellationToken cancellation = default);

    /// <summary>
    /// Runs a configured agent task with optional input attachments, JSON Schema,
    /// custom timeout, and live progress reporting.
    /// </summary>
    /// <param name="request">Task input, instructions, attachments, schema, and timeout</param>
    /// <param name="progress">Optional progress callback receiving queued, running, and waiting updates</param>
    /// <param name="cancellation">Cancels the queued or running task promptly</param>
    ValueTask<AgentResult> RunAsync(AgentRequest request, IProgress<AgentProgress>? progress = null, CancellationToken cancellation = default);

    /// <summary>
    /// Runs a configured agent task and deserializes its structured response into <typeparamref name="T"/>.
    /// </summary>
    /// <typeparam name="T">Plain C# record or DTO type describing the expected structured output</typeparam>
    /// <param name="request">Task input, instructions, attachments, optional schema override, and timeout</param>
    /// <param name="progress">Optional progress callback receiving queued, running, and waiting updates</param>
    /// <param name="cancellation">Cancels the queued or running task promptly</param>
    ValueTask<AgentResult<T>> RunAsync<T>(AgentRequest request, IProgress<AgentProgress>? progress = null, CancellationToken cancellation = default);

}
