namespace GenHTTP.Lambda.Services.Diagnostics;

/// <summary>
/// Who the current piece of work is being done for.
/// </summary>
/// <remarks>
/// Set once at the outside of every request and read back by anything that
/// writes a line while it is being served - so a lambda's print, an error the
/// server logged and the request line itself all name the same caller without
/// any of them having to be handed it.
/// </remarks>
public static class Caller
{

    private static readonly AsyncLocal<CallerInfo?> Current = new();

    /// <summary>
    /// The request being served here, or nothing.
    /// </summary>
    public static CallerInfo? Ambient => Current.Value;

    /// <summary>
    /// Names the caller of what is done here until it is left again.
    /// </summary>
    /// <remarks>
    /// Left by a value rather than an object: it is entered for every request,
    /// and only ever in a <c>using</c>.
    /// </remarks>
    public static Leave Enter(CallerInfo caller)
    {
        var previous = Current.Value;

        Current.Value = caller;

        return new Leave(previous);
    }

    /// <summary>
    /// Names the caller there was before again, when disposed.
    /// </summary>
    public readonly struct Leave(CallerInfo? previous) : IDisposable
    {
        public void Dispose() => Current.Value = previous;
    }

}
