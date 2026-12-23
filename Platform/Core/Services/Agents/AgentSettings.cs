namespace GenHTTP.Lambda.Services.Agents;

/// <summary>
/// What the operator decided about the installation's agent: whether it
/// builds and changes apps here, which default option values and limits
/// apply to build/change runs, and the same for app tasks and for the
/// operator's own runs.
/// </summary>
/// <remarks>
/// Kept by the names the integration gives its options and their values,
/// which the platform never reads: what is decided about an option the
/// integration does not have (any more) is kept and applies again once it
/// does, and an option nothing was decided about uses the integration's own
/// default.
/// </remarks>
/// <param name="Builds">Whether the workspace on /build builds new apps. Off, it only explains how to connect an agent of one's own.</param>
/// <param name="Changes">Whether owners may ask the agent about their apps - in the workspace and the editor's Change section.</param>
/// <param name="Defaults">Optional operator overrides for build/change run options, by option name; omitted entries use the integration's default</param>
/// <param name="Limits">What a build/change run may take, where the agent holds runs to limits; nothing of either for what the integration holds a run to by default</param>
/// <param name="TaskOptions">Optional operator overrides for app-task provider options; omitted entries use the integration's task defaults</param>
/// <param name="TaskLimits">Optional operator maximum timeout (seconds) and turns for app tasks; null entries use the integration's task defaults</param>
/// <param name="OperatorOptions">What the runs of the panel's assistant run on, by option name; omitted entries use the integration's default - never what builds run on</param>
/// <param name="OperatorLimits">What a run of the assistant's may take; null entries use the integration's default, zero is no limit</param>
public sealed record AgentSettings(bool Builds, bool Changes,
                                   IReadOnlyDictionary<string, string> Defaults, LimitSetting Limits,
                                   IReadOnlyDictionary<string, string>? TaskOptions = null, LimitSetting? TaskLimits = null,
                                   IReadOnlyDictionary<string, string>? OperatorOptions = null, LimitSetting? OperatorLimits = null)
{

    /// <summary>
    /// What an installation decided before its operator decided anything:
    /// building and changing on, integration defaults for every option, and
    /// runs held to what the agent holds them to by default.
    /// </summary>
    public static readonly AgentSettings Default = new(true, true,
                                                       new Dictionary<string, string>(), LimitSetting.Agents,
                                                       new Dictionary<string, string>(), LimitSetting.Agents,
                                                       new Dictionary<string, string>(), LimitSetting.Agents);

    /// <summary>Resolved non-null task option overrides.</summary>
    public IReadOnlyDictionary<string, string> EffectiveTaskOptions => TaskOptions ?? EmptyOptions;

    /// <summary>Resolved non-null task limit overrides.</summary>
    public LimitSetting EffectiveTaskLimits => TaskLimits ?? LimitSetting.Agents;

    /// <summary>Resolved non-null option overrides for the operator's runs.</summary>
    public IReadOnlyDictionary<string, string> EffectiveOperatorOptions => OperatorOptions ?? EmptyOptions;

    /// <summary>Resolved non-null limits of the operator's runs.</summary>
    public LimitSetting EffectiveOperatorLimits => OperatorLimits ?? LimitSetting.Agents;

    private static readonly IReadOnlyDictionary<string, string> EmptyOptions = new Dictionary<string, string>(StringComparer.Ordinal);

}
