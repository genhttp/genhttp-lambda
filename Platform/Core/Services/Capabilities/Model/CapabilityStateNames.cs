namespace GenHTTP.Lambda.Services.Capabilities.Model;

/// <summary>
/// What the standing of a capability is called wherever it leaves the platform.
/// </summary>
public static class CapabilityStateNames
{

    public static string Name(CapabilityState state) => state switch
    {
        CapabilityState.Active => "Active",
        CapabilityState.Available => "Available",
        CapabilityState.Requestable => "Requestable",
        CapabilityState.Pending => "Pending",
        CapabilityState.Denied => "Denied",
        _ => "Unavailable"
    };

}
