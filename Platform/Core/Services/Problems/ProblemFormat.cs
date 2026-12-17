using System.Text.Json;

using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Problems.Model;

namespace GenHTTP.Lambda.Services.Problems;

/// <summary>
/// How a problem is kept in its row and read from it: the details and the
/// lists of servers and releases as JSON.
/// </summary>
/// <remarks>
/// Read tolerantly: a row written by a later release, or one whose JSON was
/// cut, still reads - as what could be read of it - rather than failing the
/// operator's list.
/// </remarks>
internal static class ProblemFormat
{

    /// <summary>
    /// How many servers and releases a problem keeps, the ones seen last.
    /// </summary>
    public const int MostSeenBy = 10;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    #region Rows

    public static Problem Read(ProblemEntity row)
    {
        var lambda = row.LambdaKey is { } key ? new ProblemLambda(row.LambdaId, key, row.Version) : null;

        var trail = new ProblemTrail(List(row.Nodes), List(row.Releases), row.NewestRelease,
                                     row.Dismissed, row.DismissedNote, row.Resolved, Known(row.Resolution), row.ResolvedNote);

        return new Problem(row.Id, row.Kind, row.State, lambda, row.Summary, Details(row.Details),
                           row.FirstSeen, row.LastSeen, row.Occurrences, trail);
    }

    public static string? Write(ProblemDetails details)
        => details is { Name: null, Message: null, Diagnostics.Count: 0 } ? null : JsonSerializer.Serialize(details, Json);

    #endregion

    #region Seen by

    /// <summary>
    /// A list of what saw a problem with one more at its end - moved there
    /// where it was in it - and the oldest left out beyond the most kept.
    /// </summary>
    public static string Seen(string? stored, string by)
    {
        var list = List(stored).Where(s => s != by).ToList();

        list.Add(by);

        return JsonSerializer.Serialize(list.Skip(Math.Max(0, list.Count - MostSeenBy)).ToList(), Json);
    }

    /// <summary>
    /// The releases that saw a problem with one more, in their order - the
    /// newest last - and the oldest left out beyond the most kept.
    /// </summary>
    public static string Released(string? stored, string release)
    {
        var list = List(stored);

        if (!list.Contains(release))
        {
            list.Add(release);
        }

        list.Sort(ReleaseOrder.Compare);

        return JsonSerializer.Serialize(list.Skip(Math.Max(0, list.Count - MostSeenBy)).ToList(), Json);
    }

    #endregion

    #region Helpers

    private static List<string> List(string? stored)
    {
        if (string.IsNullOrEmpty(stored))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<string>>(stored, Json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static ProblemDetails Details(string? stored)
    {
        if (string.IsNullOrEmpty(stored))
        {
            return ProblemDetails.None;
        }

        try
        {
            var details = JsonSerializer.Deserialize<ProblemDetails>(stored, Json);

            return details == null ? ProblemDetails.None : details with { Diagnostics = details.Diagnostics ?? [] };
        }
        catch (JsonException)
        {
            return ProblemDetails.None;
        }
    }

    private static ProblemResolution? Known(ProblemResolution? resolution)
        => resolution is { } known && Enum.IsDefined(known) ? known : null;

    #endregion

}
