namespace GenHTTP.Lambda.Services.Agents;

/// <summary>
/// What a caller changes of the agent's settings: what is left out stays as
/// it is.
/// </summary>
/// <param name="Builds">Whether the workspace on /build builds new apps</param>
/// <param name="Changes">Whether owners may ask the agent about their apps</param>
/// <param name="Defaults">Optional operator overrides for build/change run options; empty value clears back to integration default</param>
/// <param name="Limits">What a build/change run may take, replacing what was set: nothing of either for the agent's default, zero for no limit</param>
/// <param name="TaskOptions">Optional operator overrides for app-task options; empty value clears back to integration default</param>
/// <param name="TaskLimits">Optional maximum timeout (seconds) and turns for app tasks; null clears back to integration default</param>
/// <param name="OperatorOptions">Optional overrides for the runs of the panel's assistant; empty value clears back to integration default</param>
/// <param name="OperatorLimits">What a run of the assistant's may take, replacing what was set: nothing of either for the agent's default, zero for no limit</param>
public sealed record AgentSettingsChange(bool? Builds = null, bool? Changes = null,
                                         IReadOnlyDictionary<string, string?>? Defaults = null,
                                         LimitSetting? Limits = null,
                                         IReadOnlyDictionary<string, string?>? TaskOptions = null,
                                         LimitSetting? TaskLimits = null,
                                         IReadOnlyDictionary<string, string?>? OperatorOptions = null,
                                         LimitSetting? OperatorLimits = null);
