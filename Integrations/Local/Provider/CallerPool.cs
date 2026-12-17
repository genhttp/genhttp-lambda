using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

using GenHTTP.Lambda.Api.Logging;

namespace GenHTTP.Lambda.Integrations.Local.Provider;

/// <summary>
/// Hands back one shared instance of a caller that keeps recurring.
/// </summary>
/// <remarks>
/// A million events from a few dozen callers is a million references and a
/// few dozen callers, not a million of them - which is the difference between
/// a caller costing eight bytes an event and costing a few hundred. The same
/// address, agent and place come back with every request they make.
///
/// Bounded, because the whole point is that the set is small: callers that
/// turn out to be a million distinct addresses stop being pooled rather than
/// becoming a second copy of the log. Past the bound a caller is kept as it
/// came, so the pool degrades into doing nothing rather than into a leak.
///
/// Asked for every event, and finding a caller by its value hashes all of
/// it, its agent of some hundred characters included - so the callers held
/// that were handed in lately are known by reference too, a slot each: a
/// platform that names a visitor by the same caller every time has it found
/// without hashing anything (see <c>LogCallers</c>), and one that names
/// them anew does what it did before.
/// </remarks>
internal sealed class CallerPool(int most = 4096)
{
    /// <summary>
    /// How many callers are known by reference - a power of two.
    /// </summary>
    private const int Slots = 256;

    private readonly ConcurrentDictionary<LogCaller, LogCaller> _held = new();

    /// <summary>
    /// Callers handed in that are the ones kept for them, a slot each.
    /// </summary>
    private readonly LogCaller?[] _known = new LogCaller?[Slots];

    public LogCaller? Share(LogCaller? caller)
    {
        if (caller == null)
        {
            return null;
        }

        ref var slot = ref _known[RuntimeHelpers.GetHashCode(caller) & (Slots - 1)];

        if (ReferenceEquals(Volatile.Read(ref slot), caller))
        {
            return caller;
        }

        var held = Find(caller);

        if (ReferenceEquals(held, caller))
        {
            Volatile.Write(ref slot, caller);
        }

        return held;
    }

    private LogCaller Find(LogCaller caller)
    {
        if (_held.TryGetValue(caller, out var held))
        {
            return held;
        }

        if (_held.Count >= most)
        {
            return caller;
        }

        return _held.GetOrAdd(caller, caller);
    }

}
