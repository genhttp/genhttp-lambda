namespace GenHTTP.Lambda.Data.Entities;

/// <summary>
/// What a decision about a capability of a lambda is called wherever it
/// leaves the platform.
/// </summary>
public static class CapabilityGrantStatusNames
{

    public static string? Name(CapabilityGrantStatus? status) => status switch
    {
        CapabilityGrantStatus.Requested => "Requested",
        CapabilityGrantStatus.Allowed => "Allowed",
        CapabilityGrantStatus.Declined => "Declined",
        _ => null
    };

    /// <summary>
    /// The state of a name, in any case.
    /// </summary>
    public static bool TryRead(string? name, out CapabilityGrantStatus status)
    {
        foreach (var known in Enum.GetValues<CapabilityGrantStatus>())
        {
            if (string.Equals(name?.Trim(), Name(known), StringComparison.OrdinalIgnoreCase))
            {
                status = known;
                return true;
            }
        }

        status = default;
        return false;
    }

}
