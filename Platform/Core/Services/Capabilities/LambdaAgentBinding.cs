using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Capabilities.Agent;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// Per-lambda <see cref="ILambdaAgent"/> binding injected into compiled lambda
/// assemblies as <c>Agent</c>.
/// </summary>
/// <remarks>
/// Implements <see cref="ISeverable"/> so disposing a <see cref="LambdaPlatform"/>
/// cancels in-flight tasks and drops the reference to <see cref="AgentTaskExecutor"/>,
/// ensuring a lambda caching <c>Agent</c> in a static field cannot retain a disposed platform.
/// </remarks>
internal sealed class LambdaAgentBinding(long lambdaId, AgentTaskExecutor executor) : ILambdaAgent, ISeverable
{
    private readonly CancellationTokenSource _severed = new();

    private volatile AgentTaskExecutor? _executor = executor;

    public ValueTask<AgentResult> AskAsync(string prompt, string? systemPrompt = null, CancellationToken cancellation = default)
        => RunAsync(new AgentRequest(prompt, systemPrompt), null, cancellation);

    public ValueTask<AgentResult<T>> AskAsync<T>(string prompt, string? systemPrompt = null, CancellationToken cancellation = default)
        => RunAsync<T>(new AgentRequest(prompt, systemPrompt), null, cancellation);

    public ValueTask<AgentResult> RunAsync(AgentRequest request, IProgress<AgentProgress>? progress = null, CancellationToken cancellation = default)
    {
        if (_executor is not { } runner)
        {
            return ValueTask.FromResult(new AgentResult(AgentResultStatus.Unavailable, [], "The platform is shutting down."));
        }

        return runner.RunAsync(lambdaId, request, progress, cancellation, _severed.Token);
    }

    public ValueTask<AgentResult<T>> RunAsync<T>(AgentRequest request, IProgress<AgentProgress>? progress = null, CancellationToken cancellation = default)
    {
        if (_executor is not { } runner)
        {
            return ValueTask.FromResult(new AgentResult<T>(AgentResultStatus.Unavailable, default, [], "The platform is shutting down."));
        }

        return runner.RunAsync<T>(lambdaId, request, progress, cancellation, _severed.Token);
    }

    public void Sever()
    {
        _executor = null;

        try
        {
            _severed.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // already severed
        }
    }

}
