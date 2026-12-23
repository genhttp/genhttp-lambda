using System.Text;
using System.Text.RegularExpressions;

namespace GenHTTP.Lambda.Services.Agents;

/// <summary>
/// Puts editor keys, and the credential of a run, out of sight in what a run
/// of the operator's says, before it is kept.
/// </summary>
/// <remarks>
/// <para>
/// Such a run reads editor keys to change lambdas with, and is told never to
/// repeat one. That it does not is not left to it: what it says is read in the
/// panel for a month, copied into tickets and handed to its next run, and a
/// key in there would own the lambda it belongs to. So every line, answer and
/// text file of such a run goes through here on its way into the records.
/// </para>
/// <para>
/// An editor key is known by its shape - 32 characters of the alphabet keys
/// are made of (<see cref="Meta.LambdaKeys"/>), which has no vowels, so no word
/// is one. A credential is 32 hex digits, as the key of a draft or the id of a
/// file is, which belong in an answer; so it is known by its hash.
/// </para>
/// </remarks>
public static partial class KeyMask
{

    public const string EditorKey = "(editor key)";

    public const string Credential = "(credential)";

    /// <summary>
    /// The text without the editor keys in it, and without the credential the
    /// given hash is of.
    /// </summary>
    public static string? Apply(string? text, string? ticket = null)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        var masked = EditorKeys().Replace(text, EditorKey);

        return ticket == null ? masked : Credentials().Replace(masked, found => AgentCredentials.HashOf(found.Value) == ticket ? Credential : found.Value);
    }

    /// <summary>
    /// The same for a file, where it is text: a picture or an archive is left
    /// as it is.
    /// </summary>
    public static ReadOnlyMemory<byte> Apply(ReadOnlyMemory<byte> content, string? ticket = null)
    {
        string text;

        try
        {
            text = Strict.GetString(content.Span);
        }
        catch (DecoderFallbackException)
        {
            return content;
        }

        var masked = Apply(text, ticket);

        return masked == text ? content : Strict.GetBytes(masked!);
    }

    private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    [GeneratedRegex("(?<![A-Za-z0-9])[bcdfghjkmnpqrstvwxyz23456789]{32}(?![A-Za-z0-9])")]
    private static partial Regex EditorKeys();

    [GeneratedRegex("(?<![A-Za-z0-9])[0-9a-f]{32}(?![A-Za-z0-9])")]
    private static partial Regex Credentials();

}
