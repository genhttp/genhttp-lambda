using System.Runtime.CompilerServices;

using GenHTTP.Lambda.Api.Logging;

namespace GenHTTP.Lambda.Services.Diagnostics;

/// <summary>
/// The callers the log names, one for every visitor, so that the lines of
/// a visitor's requests name the same caller rather than one each.
/// </summary>
/// <remarks>
/// Every request names its caller on its line, and the log keeps one caller
/// for all lines naming the same: a new one for every request cost making
/// it, and the log hashing its agent - some hundred characters - to find
/// the one it keeps, and copying the line to name that one instead.
///
/// The agent and the domain are found by the strings themselves, which are
/// the same for every request that sends them (<c>HeaderStrings</c>, the
/// domain registry), so neither is hashed; a caller whose strings are not
/// those is simply made anew. A slot per caller: two on one slot take
/// turns, the newer kept, and nothing grows.
/// </remarks>
public sealed class LogCallers
{
    /// <summary>
    /// How many callers are kept, at most - a power of two.
    /// </summary>
    private const int Slots = 256;

    private readonly LogCaller?[] _slots = new LogCaller?[Slots];

    #region Functionality

    /// <summary>
    /// The caller with these parts, the one named before where there is one.
    /// </summary>
    public LogCaller Of(string? address, string? agent, string? country, string? place, string? domain)
    {
        var hash = HashCode.Combine(address, RuntimeHelpers.GetHashCode(agent), country, place, RuntimeHelpers.GetHashCode(domain));

        ref var slot = ref _slots[hash & (Slots - 1)];

        var kept = Volatile.Read(ref slot);

        if (kept != null && ReferenceEquals(kept.Agent, agent) && ReferenceEquals(kept.Domain, domain)
         && kept.Address == address && kept.Country == country && kept.Place == place)
        {
            return kept;
        }

        var made = new LogCaller(address, agent, country, place, domain);

        Volatile.Write(ref slot, made);

        return made;
    }

    #endregion

}
