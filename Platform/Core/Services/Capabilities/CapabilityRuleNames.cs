using GenHTTP.Lambda.Api.Capabilities;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// What a rule of a tier is called wherever it leaves the platform - the API,
/// MCP, the panel and the settings it is saved in - spelled out here so the
/// names never follow a rename in code.
/// </summary>
public static class CapabilityRuleNames
{

    public static string Name(CapabilityRule rule) => rule switch
    {
        CapabilityRule.Allow => "Allow",
        CapabilityRule.Ask => "Ask",
        _ => "Deny"
    };

    /// <summary>
    /// The rule of a name, in any case.
    /// </summary>
    public static bool TryRead(string? name, out CapabilityRule rule)
    {
        foreach (var known in Enum.GetValues<CapabilityRule>())
        {
            if (string.Equals(name?.Trim(), Name(known), StringComparison.OrdinalIgnoreCase))
            {
                rule = known;
                return true;
            }
        }

        rule = CapabilityRule.Deny;
        return false;
    }

}
