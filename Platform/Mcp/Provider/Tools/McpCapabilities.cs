using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Capabilities.Model;
using GenHTTP.Lambda.Services.Secrets;

namespace GenHTTP.Lambda.Mcp;

/// <summary>
/// The capabilities of a lambda as an agent reads them: keyed by id, where
/// each stands, and - where something is to be done about it - what.
/// </summary>
/// <remarks>
/// Read with every <c>read_lambda</c>, so an entry says only what applies:
/// what it holds only while it is on, the hint for asking only where asking
/// is the next step, a sentence only where the code and the standing do not
/// fit. What each capability is, is the guide's table and
/// <c>read_capability</c>'s.
/// </remarks>
internal static class McpCapabilities
{

    /// <param name="secrets">The secrets by name, which their entry lists, where they were read</param>
    public static Dictionary<string, Dictionary<string, object>> Describe(IReadOnlyList<CapabilityStanding> standings, SecretListing? secrets = null)
        => standings.ToDictionary(s => s.Capability, s => Entry(s, secrets));

    /// <summary>
    /// One capability, as <see cref="Describe"/> writes it.
    /// </summary>
    public static Dictionary<string, object> Entry(CapabilityStanding standing, SecretListing? secrets = null)
    {
        var entry = new Dictionary<string, object>();

        void Put(string key, object? value)
        {
            if (value != null)
            {
                entry[key] = value;
            }
        }

        Put("name", standing.Info.Name);
        Put("state", CapabilityStateNames.Name(standing.State));
        Put("on", standing.On);
        Put("uses", standing.Uses);

        // what it holds and may hold, while it holds anything
        if (standing is { On: true, Data: { } kept })
        {
            Put("items", kept.Items);
            Put("usedBytes", kept.UsedBytes > 0 ? kept.UsedBytes : null);
            Put("quotaBytes", kept.QuotaBytes > 0 ? kept.QuotaBytes : null);
            Put("maxItems", kept.MaxItems);
        }

        if (standing.Capability == CapabilityIds.Secrets && secrets != null && standing.On == true)
        {
            Put("names", secrets.Secrets.Select(n => n.Name).ToList());
            Put("missing", secrets.Missing.Count > 0 ? secrets.Missing : null);
        }

        if (standing.Quota is { } quota)
        {
            Put("quota", new { used = quota.Used, limit = quota.Limit, resetsAt = quota.ResetsAt, own = quota.Own });
        }

        Put("offeredIn", standing.State == CapabilityState.Unavailable && standing.Elsewhere.Count > 0
                         ? standing.Elsewhere.Select(LambdaTierNames.Name).ToList()
                         : null);

        Put("requestHint", standing.State is CapabilityState.Requestable or CapabilityState.Pending or CapabilityState.Denied
                               ? standing.Info.RequestHint
                               : null);

        Put("purpose", standing.Purpose);
        Put("operatorNote", standing.Note);
        Put("changed", standing.Status != null ? standing.Changed : null);
        Put("next", Next(standing, secrets));

        return entry;
    }

    /// <summary>
    /// What to do about a capability, where its standing and the code do not
    /// fit, or it waits for somebody.
    /// </summary>
    private static string? Next(CapabilityStanding standing, SecretListing? secrets)
    {
        var id = standing.Capability;

        if (!standing.Granted && standing.On == true)
        {
            return "Switched on from before and holding data, which the lambda may not use now. It stays the owner's, who alone deletes it.";
        }

        return standing.State switch
        {
            CapabilityState.Unavailable when standing.Uses == true
                => $"The code uses it, which lambdas of this tier may not: it does not compile.{Elsewhere(standing)}",
            CapabilityState.Unavailable
                => standing.Elsewhere.Count > 0 ? $"Not offered to lambdas of this tier.{Elsewhere(standing)}" : "Not offered on this installation.",
            CapabilityState.Requestable when standing.Uses == true
                => $"The code uses it, which needs the operator's permission: it does not compile. Tell the user; with their yes, request_capability '{id}' saying what it is for.",
            CapabilityState.Pending
                => "Asked: it waits for the operator, which may take a while and nothing tells you when. Build what does not need it meanwhile; deploy what does once it is Active.",
            CapabilityState.Denied
                => "The operator declined it. Tell the user; ask again only if they want to, with what the operator would need to know.",
            CapabilityState.Available when standing.Uses == true
                => $"The code uses it, which is switched off: calls fail until enable_capability '{id}' switches it on.",
            CapabilityState.Active when id == CapabilityIds.Secrets && secrets is { Missing.Count: > 0 }
                => "The code reads secrets that have no value yet: Secret.ReadAsync throws until the user sets them under Secrets in the editor (Keys and passwords in its simple view), or you store one they gave you with set_secret.",
            CapabilityState.Active when id == CapabilityIds.Database && standing.On == true
                => "read_database lists its tables and reads their rows.",
            _ => null
        };
    }

    private static string Elsewhere(CapabilityStanding standing)
        => standing.Elsewhere.Count > 0
            ? $" Lambdas of {string.Join(" or ", standing.Elsewhere.Select(LambdaTierNames.Name))} may have it; the operator assigns tiers."
            : string.Empty;

}
