using System.Globalization;
using System.Text.Json.Nodes;

using GenHTTP.Lambda.Api.Agents;

namespace GenHTTP.Lambda.Integrations.ClaudeCode.Provider;

/// <summary>
/// Parses one NDJSON line streamed from <c>POST /task</c> on the Claude Code
/// runner into an <see cref="AgentTaskEvent"/>, ignoring unknown future event types.
/// </summary>
internal static class RunnerTaskEvents
{

    public static AgentTaskEvent? Of(JsonNode? line)
    {
        if (line is not JsonObject happened)
        {
            return null;
        }

        var at = Text(happened["at"]) is { } text && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
            ? parsed
            : DateTimeOffset.UtcNow;

        return Text(happened["type"]) switch
        {
            "queued" => new AgentTaskQueued(at, Number(happened["position"]) is { } pos ? (int)pos : null),
            "started" => new AgentTaskStarted(at),
            "waiting" => new AgentTaskWaiting(
                at,
                WaitOf(Text(happened["reason"])),
                Text(happened["until"]) is { } until && DateTimeOffset.TryParse(until, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var when) ? when : null,
                Text(happened["detail"])),
            "completed" => new AgentTaskCompleted(
                at,
                OutcomeOf(Text(happened["outcome"])),
                ElementsOf(happened["elements"]),
                Text(happened["detail"]),
                UsageOf(happened["usage"])),
            _ => null
        };
    }

    private static AgentWaitReason WaitOf(string? reason) => reason switch
    {
        "overloaded" => AgentWaitReason.Overloaded,
        "rate-limited" => AgentWaitReason.RateLimited,
        "preparing" => AgentWaitReason.Preparing,
        _ => AgentWaitReason.Other
    };

    private static AgentTaskOutcome OutcomeOf(string? outcome) => outcome switch
    {
        "completed" => AgentTaskOutcome.Completed,
        "declined" => AgentTaskOutcome.Declined,
        "timed-out" => AgentTaskOutcome.TimedOut,
        "out-of-steps" => AgentTaskOutcome.OutOfSteps,
        "busy" => AgentTaskOutcome.Busy,
        "unavailable" => AgentTaskOutcome.Unavailable,
        "sign-in-failed" => AgentTaskOutcome.SignInFailed,
        "cancelled" => AgentTaskOutcome.Cancelled,
        _ => AgentTaskOutcome.Failed
    };

    private static IReadOnlyList<AgentTaskElement> ElementsOf(JsonNode? node)
    {
        if (node is not JsonArray list || list.Count == 0)
        {
            return [];
        }

        var result = new List<AgentTaskElement>(list.Count);

        foreach (var entry in list)
        {
            if (entry is not JsonObject item)
            {
                continue;
            }

            switch (Text(item["type"]))
            {
                case "text" when Text(item["text"]) is { } text:
                    result.Add(new AgentTaskText(text));
                    break;
                case "object" when Text(item["json"]) is { } json:
                    result.Add(new AgentTaskObject(json, Text(item["name"])));
                    break;
                case "file" when Text(item["name"]) is { } name && Content(item["content"]) is { } bytes:
                    result.Add(new AgentTaskFile(name, Text(item["mediaType"]) ?? "application/octet-stream", bytes, Text(item["description"])));
                    break;
            }
        }

        return result;
    }

    private static AgentUsage? UsageOf(JsonNode? node)
    {
        if (node is not JsonObject usage)
        {
            return null;
        }

        return new AgentUsage(Number(usage["inputTokens"]), Number(usage["outputTokens"]), Decimal(usage["cost"]), Text(usage["currency"]));
    }

    private static ReadOnlyMemory<byte>? Content(JsonNode? node)
    {
        if (Text(node) is not { } base64)
        {
            return null;
        }

        try
        {
            return Convert.FromBase64String(base64);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static long? Number(JsonNode? node) => node is JsonValue value && value.TryGetValue<long>(out var number) ? number : null;

    private static decimal? Decimal(JsonNode? node) => node is JsonValue value && value.TryGetValue<decimal>(out var number) ? number : null;

}
