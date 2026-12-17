using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using GenHTTP.Lambda.Api.Agents;
using GenHTTP.Lambda.Capabilities.Agent;
using GenHTTP.Lambda.Data;
using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Agents;
using GenHTTP.Lambda.Services.Deployment.Serialization;
using GenHTTP.Lambda.Services.Settings;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// Orchestrates app-task execution for the built-in <c>agent</c> capability:
/// validates inputs, re-verifies grants and block status at call time, enforces
/// multi-host concurrency and daily quotas, streams progress, enforces output
/// bounds, and logs metadata only.
/// </summary>
public sealed class AgentTaskExecutor(IDbContextFactory<LambdaDbContext> databases, AgentTaskQuota quota, ILimitsService limits,
                                      Lazy<ICapabilityRules> rules, Lazy<IAgentService> agents, ILogger<AgentTaskExecutor> logger,
                                      IAgentProvider? provider = null)
{
    internal const int MaxPromptLength = 100_000;
    internal const int MaxSystemPromptLength = 32_000;
    internal const int MaxOutputSchemaLength = 32_000;
    internal const long MaxTotalInputBytes = 20L * 1024 * 1024;
    internal const int MaxOutputFiles = 10;
    internal const long MaxOutputFileBytes = 10L * 1024 * 1024;
    internal const long MaxTotalOutputBytes = 25L * 1024 * 1024;

    private static readonly TimeSpan FallbackTimeout = TimeSpan.FromSeconds(120);
    private const int FallbackMaxTurns = 10;

    /// <summary>
    /// Executes an untyped agent task on behalf of <paramref name="lambdaId"/>.
    /// Never throws internal platform exceptions; operational failures return
    /// an explicit <see cref="AgentResultStatus"/> with a sanitized message.
    /// </summary>
    public async ValueTask<AgentResult> RunAsync(long lambdaId, AgentRequest request, IProgress<AgentProgress>? progress,
                                                 CancellationToken callerCancellation, CancellationToken severCancellation)
    {
        if (severCancellation.IsCancellationRequested)
        {
            return new AgentResult(AgentResultStatus.Unavailable, [], "The platform is shutting down.");
        }

        if (callerCancellation.IsCancellationRequested)
        {
            return new AgentResult(AgentResultStatus.Cancelled, [], "The task was cancelled.");
        }

        if (provider?.Tasks is not { } taskProvider)
        {
            return new AgentResult(AgentResultStatus.Unavailable, [], "The agent capability is not available on this installation.");
        }

        if (ValidateRequest(request, taskProvider.TaskCapabilities) is { } validationError)
        {
            return new AgentResult(AgentResultStatus.Failed, [], validationError);
        }

        // Re-verify at call time that the lambda still exists, is not blocked, and still holds an active grant.
        var standing = await VerifyLambdaAsync(lambdaId, callerCancellation);

        if (standing == null)
        {
            return new AgentResult(AgentResultStatus.Unavailable, [], "The agent capability is not active for this lambda.");
        }

        var (publicKey, dailyLimit) = standing.Value;

        var taskId = Guid.NewGuid().ToString("N");
        var effectiveLimits = ResolveLimits(request.Timeout, taskProvider.TaskCapabilities);
        var effectiveTimeout = effectiveLimits.Time ?? FallbackTimeout;

        // Multi-host concurrency cap: default 1 active task per lambda.
        var slotAcquired = await quota.TryAcquireSlotAsync(lambdaId, taskId, effectiveTimeout + TimeSpan.FromSeconds(30), callerCancellation);

        if (!slotAcquired)
        {
            return new AgentResult(AgentResultStatus.Busy, [], "Another agent task is already active for this lambda. Wait for it to finish and try again.");
        }

        string? reservedDay = null;
        var started = false;
        var stopwatch = Stopwatch.StartNew();

        try
        {
            var (reserved, day) = await quota.TryReserveAsync(lambdaId, dailyLimit, callerCancellation);

            if (!reserved)
            {
                return new AgentResult(AgentResultStatus.QuotaExceeded, [], "This lambda has reached its daily agent query limit. It resets at 00:00 UTC.");
            }

            reservedDay = day;

            var inputAttachments = request.Attachments is { Count: > 0 }
                ? request.Attachments.Select(a => new AgentTaskAttachment(a.Name, a.MediaType, a.Content)).ToList()
                : [];

            var attachmentBytes = inputAttachments.Sum(a => (long)a.Content.Length);

            var taskRequest = new AgentTaskRequest(
                taskId,
                request.Prompt,
                string.IsNullOrWhiteSpace(request.SystemPrompt) ? null : request.SystemPrompt,
                inputAttachments,
                string.IsNullOrWhiteSpace(request.OutputSchema) ? null : request.OutputSchema,
                agents.Value.GetSettings().EffectiveTaskOptions,
                effectiveLimits,
                ScopeOf(lambdaId));

            using var linked = CancellationTokenSource.CreateLinkedTokenSource(callerCancellation, severCancellation);
            linked.CancelAfter(effectiveTimeout);

            AgentTaskCompleted? terminal = null;

            try
            {
                await foreach (var ev in taskProvider.ExecuteTaskAsync(taskRequest, linked.Token))
                {
                    switch (ev)
                    {
                        case AgentTaskQueued queued:
                            Report(progress, new AgentProgress(AgentProgressState.Queued, queued.Position));
                            break;
                        case AgentTaskStarted:
                            started = true;
                            Report(progress, new AgentProgress(AgentProgressState.Running));
                            break;
                        case AgentTaskWaiting:
                            Report(progress, new AgentProgress(AgentProgressState.Waiting));
                            break;
                        case AgentTaskCompleted done:
                            terminal = done;
                            break;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                if (severCancellation.IsCancellationRequested)
                {
                    terminal = new AgentTaskCompleted(DateTimeOffset.UtcNow, AgentTaskOutcome.Cancelled, [], "The platform is shutting down.");
                }
                else if (callerCancellation.IsCancellationRequested)
                {
                    terminal = new AgentTaskCompleted(DateTimeOffset.UtcNow, AgentTaskOutcome.Cancelled, [], "The task was cancelled.");
                }
                else
                {
                    terminal = new AgentTaskCompleted(DateTimeOffset.UtcNow, AgentTaskOutcome.TimedOut, [], "The task exceeded its time limit.");
                }
            }
            catch (Exception)
            {
                terminal = new AgentTaskCompleted(DateTimeOffset.UtcNow, AgentTaskOutcome.Unavailable, [], "The agent service is temporarily unavailable.");
            }

            terminal ??= new AgentTaskCompleted(DateTimeOffset.UtcNow, AgentTaskOutcome.Unavailable, [], "The agent task ended without returning a result.");

            // If our local timeout fired while the provider returned Cancelled, classify it as TimedOut.
            var outcome = terminal.Outcome == AgentTaskOutcome.Cancelled
                          && linked.IsCancellationRequested
                          && !callerCancellation.IsCancellationRequested
                          && !severCancellation.IsCancellationRequested
                ? AgentTaskOutcome.TimedOut
                : terminal.Outcome;

            var status = MapStatus(outcome);
            var refund = status is AgentResultStatus.Busy or AgentResultStatus.Unavailable
                      || (status == AgentResultStatus.Cancelled && !started);

            stopwatch.Stop();

            if (refund)
            {
                await quota.RefundAsync(lambdaId, reservedDay);
            }
            else
            {
                await quota.RecordOutcomeAsync(lambdaId, reservedDay, status == AgentResultStatus.Completed, stopwatch.ElapsedMilliseconds);
            }

            // Log terse metadata only — never prompts, system prompts, responses, or attachment contents.
            logger.LogInformation("Ran agent task for lambda {Lambda} with outcome {Outcome} in {DurationMs} ms ({Attachments} attachments, {Bytes} bytes)",
                                  publicKey, status, stopwatch.ElapsedMilliseconds, inputAttachments.Count, attachmentBytes);

            if (status != AgentResultStatus.Completed)
            {
                return new AgentResult(status, [], SanitizeError(status, terminal.Detail));
            }

            if (!TryConvertElements(terminal.Elements, out var elements, out var outputError))
            {
                return new AgentResult(AgentResultStatus.Failed, [], outputError);
            }

            return new AgentResult(AgentResultStatus.Completed, elements);
        }
        catch (OperationCanceledException) when (callerCancellation.IsCancellationRequested || severCancellation.IsCancellationRequested)
        {
            if (reservedDay != null && !started)
            {
                await quota.RefundAsync(lambdaId, reservedDay);
            }

            return new AgentResult(AgentResultStatus.Cancelled, [], "The task was cancelled.");
        }
        catch (Exception)
        {
            if (reservedDay != null && !started)
            {
                await quota.RefundAsync(lambdaId, reservedDay);
            }

            return new AgentResult(AgentResultStatus.Unavailable, [], "The agent service is temporarily unavailable.");
        }
        finally
        {
            await quota.ReleaseSlotAsync(lambdaId, taskId);
        }
    }

    /// <summary>
    /// Executes a typed agent task, generating a JSON Schema for <typeparamref name="T"/>
    /// when not explicitly supplied and validating/deserializing the structured output.
    /// </summary>
    public async ValueTask<AgentResult<T>> RunAsync<T>(long lambdaId, AgentRequest request, IProgress<AgentProgress>? progress,
                                                       CancellationToken callerCancellation, CancellationToken severCancellation)
    {
        var schema = request.OutputSchema;

        if (string.IsNullOrWhiteSpace(schema))
        {
            if (!AgentTaskSchema.TryGenerate<T>(out schema, out var schemaError))
            {
                return new AgentResult<T>(AgentResultStatus.Failed, default, [], schemaError);
            }
        }

        var raw = await RunAsync(lambdaId, request with { OutputSchema = schema }, progress, callerCancellation, severCancellation);

        if (!raw.Succeeded)
        {
            return new AgentResult<T>(raw.Status, default, raw.Elements, raw.Error);
        }

        var structured = raw.Objects.FirstOrDefault();

        if (structured != null && AgentTaskSchema.TryDeserialize<T>(structured.Value, out var value))
        {
            return new AgentResult<T>(AgentResultStatus.Completed, value, raw.Elements);
        }

        return new AgentResult<T>(AgentResultStatus.Failed, default, raw.Elements,
                                  $"The agent's output did not match the requested type '{typeof(T).Name}'.");
    }

    private async ValueTask<(string PublicKey, int? DailyLimit)?> VerifyLambdaAsync(long lambdaId, CancellationToken cancellation)
    {
        try
        {
            await using var database = await databases.CreateDbContextAsync(cancellation);

            var lambda = await database.Lambdas.AsNoTracking()
                                       .Where(l => l.Id == lambdaId)
                                       .Select(l => new { l.PublicKey, l.Tier, l.Blocked, l.AgentQueriesPerDay })
                                       .FirstOrDefaultAsync(cancellation);

            if (lambda == null || lambda.Blocked != null)
            {
                return null;
            }

            var grant = await database.CapabilityGrants.AsNoTracking()
                                      .Where(g => g.LambdaId == lambdaId && g.Capability == CapabilityIds.Agent)
                                      .Select(g => (CapabilityGrantStatus?)g.Status)
                                      .FirstOrDefaultAsync(cancellation);

            if (!rules.Value.Grants(CapabilityIds.Agent, lambda.Tier, grant))
            {
                return null;
            }

            var limit = lambda.AgentQueriesPerDay ?? limits.PolicyOf(lambda.Tier).AgentQueriesPerDay;

            return (lambda.PublicKey, limit);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private AgentLimits ResolveLimits(TimeSpan? requestedTimeout, AgentTaskCapabilities capabilities)
    {
        var configured = agents.Value.GetSettings().EffectiveTaskLimits;

        var maxTimeout = configured.Seconds is { } sec and > 0
            ? TimeSpan.FromSeconds(sec)
            : capabilities.Limits.Default.Time ?? FallbackTimeout;

        var effectiveTimeout = requestedTimeout is { } asked && asked > TimeSpan.Zero && asked < maxTimeout
            ? asked
            : maxTimeout;

        var effectiveSteps = configured.Steps is { } steps and > 0
            ? steps
            : capabilities.Limits.Default.Steps ?? FallbackMaxTurns;

        return new AgentLimits(effectiveTimeout, effectiveSteps);
    }

    private static string? ValidateRequest(AgentRequest request, AgentTaskCapabilities capabilities)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.Prompt))
        {
            return "A non-empty prompt is required.";
        }

        if (request.Prompt.Length > MaxPromptLength)
        {
            return $"Prompt exceeds the maximum length of {MaxPromptLength} characters.";
        }

        if (request.SystemPrompt is { Length: > MaxSystemPromptLength })
        {
            return $"SystemPrompt exceeds the maximum length of {MaxSystemPromptLength} characters.";
        }

        if (request.Timeout is { } timeout && timeout <= TimeSpan.Zero)
        {
            return "Timeout must be greater than zero.";
        }

        if (!string.IsNullOrWhiteSpace(request.OutputSchema))
        {
            if (request.OutputSchema.Length > MaxOutputSchemaLength)
            {
                return $"OutputSchema exceeds the maximum length of {MaxOutputSchemaLength} characters.";
            }

            if (!AgentTaskSchema.IsValidJsonSchema(request.OutputSchema))
            {
                return "OutputSchema must be a valid JSON Schema document.";
            }
        }

        if (request.Attachments is { Count: > 0 } attachments)
        {
            var policy = capabilities.Attachments;

            if (policy == null)
            {
                return "This agent integration does not accept input attachments for tasks.";
            }

            if (attachments.Count > policy.MaxCount)
            {
                return $"At most {policy.MaxCount} input attachments may be sent per task.";
            }

            long totalBytes = 0;

            foreach (var file in attachments)
            {
                if (string.IsNullOrWhiteSpace(file.Name) || file.Name.Length > 120 || file.Name.Contains("..") || file.Name.IndexOfAny(['/', '\\', '\r', '\n', '\0']) >= 0)
                {
                    return "Attachment file names must be plain filenames without paths (at most 120 characters).";
                }

                if (string.IsNullOrWhiteSpace(file.MediaType) || !policy.Takes(file.MediaType))
                {
                    return $"Attachment media type '{file.MediaType}' is not accepted.";
                }

                if (file.Content.Length > policy.MaxBytes)
                {
                    return $"Attachment '{file.Name}' exceeds the per-file limit of {policy.MaxBytes} bytes.";
                }

                totalBytes += file.Content.Length;

                if (totalBytes > MaxTotalInputBytes)
                {
                    return $"Total input attachment payload exceeds the limit of {MaxTotalInputBytes} bytes.";
                }
            }
        }

        return null;
    }

    private static bool TryConvertElements(IReadOnlyList<AgentTaskElement> raw, out IReadOnlyList<AgentElement> elements, out string? error)
    {
        var list = new List<AgentElement>(raw.Count);
        var fileCount = 0;
        long totalFileBytes = 0;

        foreach (var item in raw)
        {
            switch (item)
            {
                case AgentTaskText text:
                    list.Add(new TextElement(text.Text));
                    break;

                case AgentTaskObject obj:
                    try
                    {
                        list.Add(new ObjectElement(LambdaJsonSerializer.ParseBounded(obj.Json), obj.Name));
                    }
                    catch (Exception e) when (e is JsonException or InvalidOperationException)
                    {
                        elements = [];
                        error = "The agent produced invalid JSON for a structured output element.";
                        return false;
                    }
                    break;

                case AgentTaskFile file:
                    fileCount++;

                    if (fileCount > MaxOutputFiles)
                    {
                        elements = [];
                        error = $"The agent returned more than the maximum of {MaxOutputFiles} output files.";
                        return false;
                    }

                    if (file.Content.Length > MaxOutputFileBytes)
                    {
                        elements = [];
                        error = "An output file returned by the agent exceeded the per-file size limit.";
                        return false;
                    }

                    totalFileBytes += file.Content.Length;

                    if (totalFileBytes > MaxTotalOutputBytes)
                    {
                        elements = [];
                        error = "Output files returned by the agent exceeded the total size limit.";
                        return false;
                    }

                    list.Add(new FileElement(file.Name, file.MediaType, file.Content, file.Description));
                    break;
            }
        }

        elements = list;
        error = null;
        return true;
    }

    private static AgentResultStatus MapStatus(AgentTaskOutcome outcome) => outcome switch
    {
        AgentTaskOutcome.Completed => AgentResultStatus.Completed,
        AgentTaskOutcome.Declined => AgentResultStatus.Declined,
        AgentTaskOutcome.TimedOut or AgentTaskOutcome.OutOfSteps => AgentResultStatus.TimedOut,
        AgentTaskOutcome.Busy => AgentResultStatus.Busy,
        AgentTaskOutcome.Unavailable or AgentTaskOutcome.SignInFailed => AgentResultStatus.Unavailable,
        AgentTaskOutcome.Cancelled => AgentResultStatus.Cancelled,
        _ => AgentResultStatus.Failed
    };

    private static string SanitizeError(AgentResultStatus status, string? detail) => status switch
    {
        AgentResultStatus.Declined => string.IsNullOrWhiteSpace(detail) ? "The agent declined this request." : detail.Trim(),
        AgentResultStatus.TimedOut => "The agent task exceeded its time or turn limit.",
        AgentResultStatus.QuotaExceeded => "This lambda has reached its daily agent query limit.",
        AgentResultStatus.Busy => "The agent is currently busy. Try again shortly.",
        AgentResultStatus.Unavailable => "The agent service is temporarily unavailable.",
        AgentResultStatus.Cancelled => "The task was cancelled.",
        _ => string.IsNullOrWhiteSpace(detail) ? "The agent task failed." : detail.Trim()
    };

    private static void Report(IProgress<AgentProgress>? progress, AgentProgress update)
    {
        try
        {
            progress?.Report(update);
        }
        catch (Exception)
        {
            // Never let a faulty progress callback abort execution or leak internals.
        }
    }

    private static string ScopeOf(long lambdaId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"lambda:{lambdaId}"));
        return Convert.ToHexStringLower(hash)[..16];
    }

}
