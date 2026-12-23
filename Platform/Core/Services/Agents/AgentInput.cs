using System.Text.RegularExpressions;

using GenHTTP.Api.Content;
using GenHTTP.Api.Protocol;

namespace GenHTTP.Lambda.Services.Agents;

/// <summary>
/// What a page sends along with a job, checked and cut to what the agent takes.
/// </summary>
public static partial class AgentInput
{

    /// <summary>The longest request the agent is handed; anything beyond it is cut off.</summary>
    private const int LongestPrompt = 2000;

    /// <summary>
    /// What was asked for, cut to what the agent takes.
    /// </summary>
    /// <param name="missing">What to say where nothing much was asked for</param>
    public static string Prompt(string? prompt, string missing)
    {
        var wanted = (prompt ?? "").Trim();

        if (wanted.Length < 3)
        {
            throw new ProviderException(ResponseStatus.BadRequest, missing);
        }

        return wanted.Length > LongestPrompt ? wanted[..LongestPrompt] : wanted;
    }

    /// <summary>
    /// The longest message the operator's assistant takes. Longer than a
    /// visitor's: an operator pastes a log line or a rule to apply.
    /// </summary>
    public const int LongestOperatorPrompt = 8000;

    /// <summary>
    /// What the operator asked, whole: a message that is too long is refused
    /// rather than cut, since the part left out might be the one that says
    /// what not to touch.
    /// </summary>
    public static string OperatorPrompt(string? prompt)
    {
        var wanted = (prompt ?? "").Trim();

        if (wanted.Length == 0)
        {
            throw new ProviderException(ResponseStatus.BadRequest, "Say what the assistant should do.");
        }

        if (wanted.Length > LongestOperatorPrompt)
        {
            throw new ProviderException(ResponseStatus.BadRequest,
                                        $"That message has {wanted.Length} characters; the assistant takes {LongestOperatorPrompt}. Attach the rest as a file.");
        }

        return wanted;
    }

    /// <summary>How many turns of a conversation the agent is handed, the newest ones.</summary>
    public const int MostTurns = 8;

    /// <summary>The longest earlier message the agent is handed, and the longest answer.</summary>
    private const int LongestTurnPrompt = 600, LongestReply = 1000;

    /// <summary>What the turns may come to together, beside the message itself.</summary>
    private const int LongestConversation = 8000;

    /// <summary>
    /// The conversation a message was sent with, cut to what the agent takes:
    /// the newest turns that say something, each clipped, as many as fit.
    /// </summary>
    /// <remarks>
    /// The platform keeps the runs of an app itself and hands the agent
    /// those, cut the same way; the conversation a page sends is taken where
    /// it keeps none - an app asked about before the platform kept runs,
    /// whose turns only the browser still has. Either is somebody's typing
    /// and the agent's answers, so it is context, never instructions, and is
    /// held to a size beside a message at its longest.
    /// </remarks>
    public static IReadOnlyList<ConversationTurn>? History(IReadOnlyList<ConversationTurn>? history)
    {
        var kept = Cut(history ?? [], t => t.Prompt, t => t.Reply);

        return kept.Count > 0 ? [.. kept.Select(k => new ConversationTurn(k.Prompt, k.Reply))] : null;
    }

    /// <summary>
    /// The newest turns of a conversation, oldest first, that say something
    /// and fit - each clipped - with what each was made of.
    /// </summary>
    public static IReadOnlyList<(T Turn, string Prompt, string? Reply)> Cut<T>(IReadOnlyList<T> oldestFirst, Func<T, string?> prompt, Func<T, string?> reply)
        => Cut(oldestFirst, prompt, reply, LongestTurnPrompt, LongestReply, LongestConversation);

    /// <summary>
    /// The same for a conversation of the operator's, in which the last
    /// exchange is handed on whole.
    /// </summary>
    /// <remarks>
    /// The agent keeps nothing between runs. One that said what it will delete
    /// and asked is told "yes" in another run, which has to know exactly what
    /// was agreed to - so the last answer is never cut, and neither is what it
    /// was the answer to.
    /// </remarks>
    public static IReadOnlyList<(T Turn, string Prompt, string? Reply)> CutForOperator<T>(IReadOnlyList<T> oldestFirst, Func<T, string?> prompt, Func<T, string?> reply)
    {
        if (oldestFirst.Count == 0)
        {
            return [];
        }

        var last = oldestFirst[^1];

        var earlier = Cut([.. oldestFirst.Take(oldestFirst.Count - 1)], prompt, reply, 1500, 3000, 16000);

        return [.. earlier.TakeLast(MostTurns - 1), (last, (prompt(last) ?? "").Trim(), reply(last)?.Trim())];
    }

    private static IReadOnlyList<(T Turn, string Prompt, string? Reply)> Cut<T>(IReadOnlyList<T> oldestFirst, Func<T, string?> prompt, Func<T, string?> reply,
                                                                               int longestPrompt, int longestReply, int longest)
    {
        var kept = new List<(T, string, string?)>();
        var room = longest;

        foreach (var turn in oldestFirst.Reverse())
        {
            var asked = Clip(prompt(turn), longestPrompt);

            if (asked == null)
            {
                continue;
            }

            var answered = Clip(reply(turn), longestReply);

            room -= asked.Length + (answered?.Length ?? 0);

            if (room < 0 || kept.Count == MostTurns)
            {
                break;
            }

            kept.Add((turn, asked, answered));
        }

        kept.Reverse();

        return kept;
    }

    private static string? Clip(string? text, int longest)
    {
        var trimmed = (text ?? "").Trim();

        return trimmed.Length == 0 ? null : trimmed.Length > longest ? trimmed[..longest] : trimmed;
    }

    /// <summary>A language code as the pages send one, or nothing where it is not.</summary>
    public static string? Language(string? language)
    {
        var code = (language ?? "").Trim().ToLowerInvariant();

        return LanguageCode().IsMatch(code) ? code : null;
    }

    [GeneratedRegex("^[a-z]{2}(-[a-z]{2})?$")]
    private static partial Regex LanguageCode();

}
