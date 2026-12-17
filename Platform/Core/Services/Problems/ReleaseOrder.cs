using System.Globalization;

namespace GenHTTP.Lambda.Services.Problems;

/// <summary>
/// Which of two releases of the platform is the newer, as semantic versions
/// order them: <c>0.9.0</c> before <c>0.18.0</c>, a pre-release before its
/// release.
/// </summary>
/// <remarks>
/// What a release is called is the platform's own (<c>Directory.Build.props</c>),
/// so this reads what it writes and orders anything else rather than refusing
/// it. A part of the version that is no number - a build a host named itself,
/// a name that is empty - comes before every number: such a server is taken
/// for older than every release, so what it builds heals nothing a release
/// saw fail. Build metadata (after a <c>+</c>) says nothing about the order.
/// </remarks>
public static class ReleaseOrder
{

    /// <summary>
    /// Less than zero where <paramref name="release"/> is older than
    /// <paramref name="other"/>, zero where they are the same release,
    /// greater than zero where it is newer.
    /// </summary>
    public static int Compare(string? release, string? other)
    {
        var (core, pre) = Split(release);
        var (otherCore, otherPre) = Split(other);

        var parts = core.Split('.');
        var otherParts = otherCore.Split('.');

        for (var i = 0; i < Math.Max(parts.Length, otherParts.Length); i++)
        {
            var compared = Number(i < parts.Length ? parts[i] : "0").CompareTo(Number(i < otherParts.Length ? otherParts[i] : "0"));

            if (compared != 0)
            {
                return compared;
            }
        }

        // a release comes after every pre-release of it
        if (pre == null || otherPre == null)
        {
            return pre == null ? (otherPre == null ? 0 : 1) : -1;
        }

        var labels = pre.Split('.');
        var otherLabels = otherPre.Split('.');

        for (var i = 0; i < Math.Min(labels.Length, otherLabels.Length); i++)
        {
            var compared = Identifier(labels[i], otherLabels[i]);

            if (compared != 0)
            {
                return compared;
            }
        }

        return labels.Length.CompareTo(otherLabels.Length);
    }

    /// <summary>
    /// The newer of two releases.
    /// </summary>
    public static string Newer(string release, string other) => Compare(release, other) >= 0 ? release : other;

    /// <summary>
    /// The version and the pre-release label, without build metadata.
    /// </summary>
    private static (string Core, string? Pre) Split(string? release)
    {
        var text = (release ?? "").Trim();

        var metadata = text.IndexOf('+');

        if (metadata >= 0)
        {
            text = text[..metadata];
        }

        // a leading v, as a tag has it
        if (text.StartsWith('v') || text.StartsWith('V'))
        {
            text = text[1..];
        }

        var dash = text.IndexOf('-');

        return dash >= 0 ? (text[..dash], text[(dash + 1)..]) : (text, null);
    }

    /// <summary>
    /// A part of the version as its number, or less than every number where
    /// it is none.
    /// </summary>
    private static long Number(string part)
        => long.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : -1;

    /// <summary>
    /// The labels of a pre-release as semantic versions order them: numbers
    /// by their value and before words, words as text.
    /// </summary>
    private static int Identifier(string left, string right)
    {
        var leftNumber = long.TryParse(left, NumberStyles.None, CultureInfo.InvariantCulture, out var l);
        var rightNumber = long.TryParse(right, NumberStyles.None, CultureInfo.InvariantCulture, out var r);

        return (leftNumber, rightNumber) switch
        {
            (true, true) => l.CompareTo(r),
            (true, false) => -1,
            (false, true) => 1,
            _ => string.CompareOrdinal(left, right)
        };
    }

}
