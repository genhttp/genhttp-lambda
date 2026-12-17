namespace GenHTTP.Lambda.Services.Deployment.Model;

/// <summary>
/// What a lambda is compiled with besides its code: the capabilities it may
/// use, and which of those that keep data its owner switched off.
/// </summary>
/// <remarks>
/// Both are part of the build rather than checked while it runs - what it may
/// use as what the compiler is handed (the assemblies, the members of its
/// environment) and what the code guard lets through, what is switched off as
/// what the code is handed for it (one that refuses every call) - so a lambda
/// built with other settings than the ones asked for is built again, which
/// runs its startup again. That is how switching off, or the operator taking
/// a capability away, takes effect: on the next request, without a deploy.
///
/// How much room its data may take is not among them: the workspace reads it
/// while it runs (<c>IDataAllowance</c>), so moving a lambda to
/// another tier, or changing what a tier allows, leaves it running as it is.
/// Nor is a lambda built again for being granted what it was built without
/// (<see cref="Covers"/>): its code compiled without it, so it does not use
/// it - only taking one away builds it again.
///
/// Compared by value, the sets as sets, since a build is kept for the
/// settings it was made with.
///
/// Every request a lambda serves asks whether the build online covers the
/// settings it was resolved with (<see cref="Covers"/>), so that is answered
/// without allocating: from the ids in order, as arrays, and at once where
/// both are the same settings - which they are until something is written,
/// since serving keeps what it resolved until then. Asking the sets
/// themselves walked them with enumerators that each allocate a stack, and
/// took a view of one for every request.
/// </remarks>
public sealed class BuildSettings : IEquatable<BuildSettings>
{
    private readonly SortedSet<string> _granted;

    private readonly SortedSet<string> _switchedOff;

    /// <summary>
    /// The ids of the sets above, in the same order - what comparing reads.
    /// </summary>
    private readonly string[] _grantedIds;

    private readonly string[] _switchedOffIds;

    #region Initialization

    /// <param name="granted">The ids of the capabilities it may use</param>
    /// <param name="switchedOff">The ids of those its owner switched off</param>
    public BuildSettings(IEnumerable<string> granted, IEnumerable<string> switchedOff)
    {
        _granted = new SortedSet<string>(granted, StringComparer.Ordinal);
        _switchedOff = new SortedSet<string>(switchedOff, StringComparer.Ordinal);

        _grantedIds = [.. _granted];
        _switchedOffIds = [.. _switchedOff];
    }

    #endregion

    #region Functionality

    /// <summary>
    /// The ids of the capabilities it may use.
    /// </summary>
    public IReadOnlySet<string> Granted => _granted;

    /// <summary>
    /// The ids of the capabilities its owner switched off.
    /// </summary>
    public IReadOnlySet<string> SwitchedOff => _switchedOff;

    /// <summary>
    /// Whether it may use the capability of this id.
    /// </summary>
    public bool Grants(string capability) => _granted.Contains(capability);

    /// <summary>
    /// Whether it is built with the capability of this id switched off by
    /// its owner.
    /// </summary>
    public bool IsSwitchedOff(string capability) => _switchedOff.Contains(capability);

    /// <summary>
    /// Whether a build made with these settings serves a lambda that is to
    /// have the given ones: it was granted nothing the other is not, and the
    /// same is switched off.
    /// </summary>
    /// <remarks>
    /// Granted more than it was built with, its code does not use it - it
    /// compiled without - so it is not built again for that.
    /// </remarks>
    public bool Covers(BuildSettings wanted)
        => ReferenceEquals(this, wanted) || (IsSubset(_grantedIds, wanted._grantedIds) && Same(_switchedOffIds, wanted._switchedOffIds));

    /// <summary>
    /// The same settings with a capability granted as well - a check of code
    /// for what it would do with it.
    /// </summary>
    public BuildSettings With(string capability) => new(_granted.Append(capability), _switchedOff);

    #endregion

    #region Equality

    public bool Equals(BuildSettings? other)
        => other is not null && (ReferenceEquals(this, other) || (Same(_grantedIds, other._grantedIds) && Same(_switchedOffIds, other._switchedOffIds)));

    public override bool Equals(object? obj) => Equals(obj as BuildSettings);

    /// <remarks>
    /// By value, as <see cref="Equals(BuildSettings?)"/>: settings are read
    /// anew whenever what serving holds about a lambda goes stale, so two that
    /// mean the same are rarely the same instance.
    /// </remarks>
    public static bool operator ==(BuildSettings? left, BuildSettings? right) => left is null ? right is null : left.Equals(right);

    public static bool operator !=(BuildSettings? left, BuildSettings? right) => !(left == right);

    public override int GetHashCode()
    {
        var hash = new HashCode();

        foreach (var id in _grantedIds)
        {
            hash.Add(id, StringComparer.Ordinal);
        }

        hash.Add('|');

        foreach (var id in _switchedOffIds)
        {
            hash.Add(id, StringComparer.Ordinal);
        }

        return hash.ToHashCode();
    }

    public override string ToString() => $"granted [{string.Join(", ", _granted)}], switched off [{string.Join(", ", _switchedOff)}]";

    #endregion

    #region Helpers

    /// <summary>
    /// Whether every id of the first, in order, is one of the second, in order.
    /// </summary>
    private static bool IsSubset(string[] ids, string[] of)
    {
        var at = 0;

        foreach (var id in ids)
        {
            // what is smaller than the id cannot be it, and both are in order
            while (at < of.Length && string.CompareOrdinal(of[at], id) < 0)
            {
                at++;
            }

            if (at == of.Length || !string.Equals(of[at], id, StringComparison.Ordinal))
            {
                return false;
            }

            at++;
        }

        return true;
    }

    private static bool Same(string[] ids, string[] other) => ids.AsSpan().SequenceEqual(other);

    #endregion

}
