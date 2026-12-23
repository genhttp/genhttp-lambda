using GenHTTP.Lambda.Api.Agents;
using GenHTTP.Lambda.Services.Meta;

namespace GenHTTP.Lambda.Services.Agents;

/// <summary>
/// Resolves what a build or change run runs on - the option values and limits
/// decided by the operator over what the integration offers - and validates
/// changes to those settings.
/// </summary>
/// <remarks>
/// The integration says what options and defaults exist
/// (<see cref="AgentCapabilities.Options"/>), and the operator decides in the
/// panel whether to override any option or limit (<see cref="AgentSettingsStore"/>).
/// Every build and change run uses those installation defaults directly.
/// </remarks>
public sealed class AgentGate(AgentSettingsStore settings)
{

    #region Offering

    /// <summary>
    /// Every option as pages describe it (for labels and display order), with
    /// the effective default configured by the operator or the integration.
    /// </summary>
    public IReadOnlyList<OfferedOption> Offer(AgentCapabilities capabilities)
    {
        var current = settings.Get();

        return [.. capabilities.Options.Select(option => new OfferedOption(option.Name, option.Label,
                    [.. option.Values.Select(v => new OfferedValue(v.Name, v.Label))],
                    DefaultOf(current, option)))];
    }

    /// <summary>
    /// The effective value of an option: the operator's override where it is
    /// still offered by the integration, otherwise the integration's default.
    /// </summary>
    public static string DefaultOf(AgentSettings current, AgentOption option) => ValueOf(current.Defaults, option);

    private static string ValueOf(IReadOnlyDictionary<string, string> set, AgentOption option)
        => set.TryGetValue(option.Name, out var chosen) && option.Value(chosen) != null
            ? chosen
            : option.Default;

    /// <summary>
    /// What a build or change run may take: what the operator set, or where
    /// left empty, what the agent holds a run to by default.
    /// </summary>
    public AgentLimits LimitsOf(AgentCapabilities capabilities) => LimitsOf(settings.Get().Limits, capabilities);

    private static AgentLimits LimitsOf(LimitSetting set, AgentCapabilities capabilities)
    {
        var fallback = capabilities.Limits.Default;

        TimeSpan? time = set.Seconds switch
        {
            null => fallback.Time,
            0 => null,
            var seconds => TimeSpan.FromSeconds(seconds.Value)
        };

        int? steps = set.Steps switch
        {
            null => fallback.Steps,
            0 => null,
            var counted => counted
        };

        return new AgentLimits(capabilities.Limits.Time ? time : capabilities.Limits.Default.Time,
                               capabilities.Limits.Steps ? steps : capabilities.Limits.Default.Steps);
    }

    #endregion

    #region Resolving

    /// <summary>
    /// Resolves the option values and limits for a new build or change run.
    /// </summary>
    public AgentChoice Resolve(AgentCapabilities capabilities)
    {
        var current = settings.Get();

        var chosen = new SortedDictionary<string, string>(StringComparer.Ordinal);

        foreach (var option in capabilities.Options)
        {
            chosen[option.Name] = DefaultOf(current, option);
        }

        return new AgentChoice(chosen, LimitsOf(capabilities));
    }

    /// <summary>
    /// The same for a run of the operator's, which has settings of its own:
    /// what is unset is the integration's default, not what builds are set to -
    /// a model chosen for strangers' builds says nothing about this.
    /// </summary>
    public AgentChoice ResolveOperator(AgentCapabilities capabilities)
    {
        var current = settings.Get();

        var chosen = new SortedDictionary<string, string>(StringComparer.Ordinal);

        foreach (var option in capabilities.Options)
        {
            chosen[option.Name] = ValueOf(current.EffectiveOperatorOptions, option);
        }

        return new AgentChoice(chosen, LimitsOf(current.EffectiveOperatorLimits, capabilities));
    }

    #endregion

    #region Deciding

    /// <summary>
    /// These settings with what a caller changed, checked against what the
    /// integration offers - or a refusal that says what cannot be kept.
    /// </summary>
    /// <remarks>
    /// Setting an option's value to empty or whitespace clears the override
    /// back to the integration's default. What is decided about an option the
    /// integration does not offer now is kept as it was.
    /// </remarks>
    /// <exception cref="LambdaException">An option, value or limit there is none of</exception>
    public static AgentSettings Change(AgentSettings current, AgentCapabilities? capabilities, AgentSettingsChange change)
    {
        var defaults = ApplyOptions(current.Defaults, change.Defaults, capabilities);
        var taskOptions = ApplyOptions(current.EffectiveTaskOptions, change.TaskOptions, capabilities);
        var operatorOptions = ApplyOptions(current.EffectiveOperatorOptions, change.OperatorOptions, capabilities);

        return new AgentSettings(change.Builds ?? current.Builds, change.Changes ?? current.Changes,
                                 defaults, Limit(change.Limits, current.Limits),
                                 taskOptions, TaskLimit(change.TaskLimits, current.EffectiveTaskLimits),
                                 operatorOptions, Limit(change.OperatorLimits, current.EffectiveOperatorLimits));
    }

    private static Dictionary<string, string> ApplyOptions(IReadOnlyDictionary<string, string> current,
                                                           IReadOnlyDictionary<string, string?>? updates,
                                                           AgentCapabilities? capabilities)
    {
        var result = new Dictionary<string, string>(current, StringComparer.Ordinal);

        foreach (var (rawName, rawValue) in updates ?? new Dictionary<string, string?>())
        {
            var name = rawName.Trim().ToLowerInvariant();
            var option = capabilities?.Option(name) ?? throw LambdaException.Invalid($"There is no option '{name}' here.");

            if (string.IsNullOrWhiteSpace(rawValue))
            {
                result.Remove(name);
                continue;
            }

            var value = rawValue.Trim().ToLowerInvariant();

            if (option.Value(value) == null)
            {
                throw LambdaException.Invalid($"There is no {option.Label.ToLowerInvariant()} '{value}' here.");
            }

            result[name] = value;
        }

        return result;
    }

    private static LimitSetting Limit(LimitSetting? change, LimitSetting current)
    {
        if (change == null)
        {
            return current;
        }

        if (change.Seconds is < 0 or > 7 * 24 * 3600 || change.Steps is < 0 or > 100_000)
        {
            throw LambdaException.Invalid("A limit is a number of seconds or steps, zero for none.");
        }

        return change;
    }

    private static LimitSetting TaskLimit(LimitSetting? change, LimitSetting current)
    {
        if (change == null)
        {
            return current;
        }

        if (change.Seconds is <= 0 or > 3600 || change.Steps is <= 0 or > 100)
        {
            throw LambdaException.Invalid("App task limits must be positive (timeout up to 3600 seconds, turns up to 100), or empty for the integration default.");
        }

        return change;
    }

    #endregion

}
