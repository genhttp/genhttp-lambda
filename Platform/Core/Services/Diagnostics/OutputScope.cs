using System.Text;

using GenHTTP.Lambda.Api.Logging;
using GenHTTP.Lambda.Services.Logging;

using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Services.Diagnostics;

/// <summary>
/// One request's worth of console output, gathered into lines and handed to
/// the log one by one.
/// </summary>
/// <remarks>
/// Console writes arrive in whatever pieces the caller chose - a character, a
/// word, a whole paragraph - so they are collected here until a newline ends
/// one. The collecting is per request rather than per process because two
/// lambdas printing at once would otherwise splice into each other.
/// </remarks>
public sealed class OutputScope(ILogService log, int most, LogLambda? lambda = null)
{

    #region Get-/Setters

    /// <summary>
    /// The lambda - or the preview of one of its features - every line
    /// gathered here is filed under, or nothing for the process's own output.
    /// </summary>
    public LogLambda? Lambda { get; } = lambda;

    /// <summary>
    /// How long one line may grow before the rest of it is dropped: somebody
    /// printing a whole response body without a newline is not owed a line of
    /// a megabyte.
    /// </summary>
    private const int MaxLine = 4000;

    /// <summary>
    /// How many lines one request may contribute before the rest is counted
    /// and dropped.
    /// </summary>
    /// <remarks>
    /// Without this a single lambda in a print loop owns the whole ring and
    /// nothing else on the installation can be read while it runs.
    /// </remarks>
    private int Most { get; } = most;

    /// <summary>
    /// The line being gathered and the lock around it, made by the first
    /// piece written.
    /// </summary>
    /// <remarks>
    /// Every request to a lambda has a scope, and most print nothing: a
    /// buffer and a lock made up front for each of them were most of what
    /// capturing output cost a request.
    /// </remarks>
    private Gathering? _gathering;

    private int Said { get; set; }

    private bool Stream { get; set; }

    #endregion

    #region Functionality

    /// <summary>
    /// Takes a piece of whatever was written.
    /// </summary>
    public void Feed(ReadOnlySpan<char> text, bool error)
    {
        var gathering = Volatile.Read(ref _gathering) ?? Interlocked.CompareExchange(ref _gathering, new Gathering(), null) ?? _gathering!;

        var pending = gathering.Pending;

        lock (gathering.Gate)
        {
            // stdout and stderr share the buffer, so a switch between them ends
            // the line rather than letting the two run together
            if (Stream != error)
            {
                if (pending.Length > 0)
                {
                    Emit(pending);
                }

                Stream = error;
            }

            foreach (var c in text)
            {
                if (c == '\n')
                {
                    Emit(pending);
                }
                else if (c != '\r')
                {
                    // past the cap the rest of the line is dropped, but the
                    // line is still closed by its newline
                    if (pending.Length < MaxLine)
                    {
                        pending.Append(c);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Writes out anything left over without a newline to end it.
    /// </summary>
    public void Settle()
    {
        // nothing written, nothing left over
        if (Volatile.Read(ref _gathering) is not { } gathering)
        {
            return;
        }

        lock (gathering.Gate)
        {
            if (gathering.Pending.Length > 0)
            {
                Emit(gathering.Pending);
            }
        }
    }

    private void Emit(StringBuilder pending)
    {
        var text = pending.ToString();

        pending.Clear();

        if (Said >= Most)
        {
            return;
        }

        Said++;

        var caller = Caller.Ambient?.Log;

        if (Said == Most)
        {
            log.Write(new LogOutput(DateTimeOffset.UtcNow, LogLevel.Warning, Lambda, caller,
                                    $"… this request printed more than {Most} lines; the rest was dropped.", false));

            return;
        }

        log.Write(new LogOutput(DateTimeOffset.UtcNow, Stream ? LogLevel.Error : LogLevel.Information, Lambda, caller, text, Stream));
    }

    #endregion

    #region Types

    private sealed class Gathering
    {
        public StringBuilder Pending { get; } = new();

        public Lock Gate { get; } = new();
    }

    #endregion

}
