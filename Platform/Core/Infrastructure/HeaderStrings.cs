using GenHTTP.Api.Protocol;

namespace GenHTTP.Lambda.Infrastructure;

/// <summary>
/// The values of headers that repeat from request to request - the program
/// a visitor uses, the hints of their browser, the host they asked for -
/// read into a string once and shared by every request that sends them
/// again.
/// </summary>
/// <remarks>
/// Read off every request for its log line, its visit and its routing: a
/// browser sends the same agent with every request, and making a string of
/// it was the largest single thing a request to a lambda allocated.
///
/// A value is kept with the reading it was read by, a static method - the
/// same value read two ways is two strings.
///
/// A slot per hash rather than a dictionary: the hash of a value is the one
/// GenHTTP computed as it handed the value out, so finding it again costs
/// comparing its bytes - where hashing the text it is made into cost more
/// than making it. Two values on one slot take turns, the newer kept; values
/// nobody sends twice (a scanner making up agents) take slots for a moment,
/// and nothing grows.
/// </remarks>
public sealed class HeaderStrings
{
    /// <summary>
    /// How many values are kept, at most - a power of two.
    /// </summary>
    private const int Slots = 256;

    /// <summary>
    /// The longest value kept; a longer one is made a string each time.
    /// </summary>
    private const int MaxKept = 512;

    private readonly Entry?[] _slots = new Entry?[Slots];

    #region Functionality

    /// <summary>
    /// The value of a header, as the given reading reads it.
    /// </summary>
    /// <param name="value">The value, as the request has it</param>
    /// <param name="read">
    /// What the value is made: a static method, whose delegate is made once
    /// and so tells it from another reading
    /// </param>
    public string? Of(ByteString? value, Func<ByteString, string?> read)
    {
        if (value is not { } header)
        {
            return null;
        }

        var sent = header.Bytes.Span;

        ref var slot = ref _slots[header.GetHashCode() & (Slots - 1)];

        var kept = Volatile.Read(ref slot);

        // compared exactly, not as the hash does: a value is kept as it was sent
        if (kept != null && ReferenceEquals(kept.Read, read) && sent.SequenceEqual(kept.Sent))
        {
            return kept.Value;
        }

        var made = read(header);

        if (sent.Length <= MaxKept)
        {
            Volatile.Write(ref slot, new Entry(sent.ToArray(), read, made));
        }

        return made;
    }

    #endregion

    #region Helpers

    /// <summary>
    /// A value as it was sent, and the string it was read as.
    /// </summary>
    private sealed record Entry(byte[] Sent, Func<ByteString, string?> Read, string? Value);

    #endregion

}
