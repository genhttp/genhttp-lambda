using System.Globalization;

using GenHTTP.Lambda.Data;
using GenHTTP.Lambda.Data.Entities;

using Microsoft.EntityFrameworkCore;

namespace GenHTTP.Lambda.Services.Agents;

/// <summary>
/// Keeps what the operator decided about the agent, in the settings of the
/// installation.
/// </summary>
/// <remarks>
/// <para>
/// Read by every page that shows a box for the agent and by every run asked
/// for, so it is read once as the platform starts (<see cref="LoadAsync"/>),
/// held in memory and only written through to the database.
/// </para>
/// <para>
/// A row each, in the table the panel's other switches and the limits are
/// kept in: <c>agent.default.{option}</c> holds an operator override for
/// build/change runs (absent for the integration's default), <c>agent.limit.*</c>
/// what a build/change run may take, <c>agent.task.option.{option}</c> and
/// <c>agent.task.limit.*</c> the same for app tasks, <c>agent.operator.option.{option}</c>
/// and <c>agent.operator.limit.*</c> for the operator's runs. The two switches keep the
/// rows they had since they moved from the site's settings (<c>build-box</c>,
/// <c>change-box</c>).
/// </para>
/// <para>
/// Legacy default rows (<c>agent.default-model</c>, <c>agent.default-effort</c>)
/// from earlier releases are still read where no <c>agent.default.*</c> row
/// overrides them, and removed once the operator saves anew.
/// </para>
/// </remarks>
public sealed class AgentSettingsStore(IDbContextFactory<LambdaDbContext> databases)
{
    private const string BuildsKey = "build-box";

    private const string ChangesKey = "change-box";

    private const string DefaultPrefix = "agent.default.";

    private const string TimeKey = "agent.limit.time";

    private const string StepsKey = "agent.limit.steps";

    private const string TaskOptionPrefix = "agent.task.option.";

    private const string TaskTimeKey = "agent.task.limit.time";

    private const string TaskStepsKey = "agent.task.limit.steps";

    private const string OperatorOptionPrefix = "agent.operator.option.";

    private const string OperatorTimeKey = "agent.operator.limit.time";

    private const string OperatorStepsKey = "agent.operator.limit.steps";

    private const string LegacyDefaultModelKey = "agent.default-model";

    private const string LegacyDefaultEffortKey = "agent.default-effort";

    /// <summary>
    /// Who is changing the settings: one at a time, across the write.
    /// </summary>
    private readonly SemaphoreSlim _turn = new(1, 1);

    private volatile AgentSettings? _current;

    #region Reading

    /// <summary>
    /// The settings as they stand.
    /// </summary>
    public AgentSettings Get()
        => _current ?? throw new InvalidOperationException("The settings of the agent are read as the platform starts, which it has not.");

    /// <summary>
    /// Reads the settings into memory, before anything is served.
    /// </summary>
    public async ValueTask LoadAsync(CancellationToken cancellation = default)
    {
        await using var database = await databases.CreateDbContextAsync(cancellation);

        var stored = await database.Settings.AsNoTracking()
                                   .Where(s => s.Key.StartsWith("agent.") || s.Key == BuildsKey || s.Key == ChangesKey)
                                   .ToDictionaryAsync(s => s.Key, s => s.Value, cancellation);

        _current = Read(stored);
    }

    private static AgentSettings Read(Dictionary<string, string> stored)
    {
        var fallback = AgentSettings.Default;

        var defaults = new Dictionary<string, string>(StringComparer.Ordinal);
        var taskOptions = new Dictionary<string, string>(StringComparer.Ordinal);
        var operatorOptions = new Dictionary<string, string>(StringComparer.Ordinal);

        if (stored.TryGetValue(LegacyDefaultModelKey, out var model) && Named(model))
        {
            defaults[AgentModelNames.ModelOption] = model;
        }

        if (stored.TryGetValue(LegacyDefaultEffortKey, out var level) && Named(level))
        {
            defaults[AgentModelNames.EffortOption] = level;
        }

        foreach (var (key, value) in stored)
        {
            if (key.StartsWith(DefaultPrefix, StringComparison.Ordinal) && Named(key[DefaultPrefix.Length..]) && Named(value))
            {
                defaults[key[DefaultPrefix.Length..]] = value;
            }

            if (key.StartsWith(TaskOptionPrefix, StringComparison.Ordinal) && Named(key[TaskOptionPrefix.Length..]) && Named(value))
            {
                taskOptions[key[TaskOptionPrefix.Length..]] = value;
            }

            if (key.StartsWith(OperatorOptionPrefix, StringComparison.Ordinal) && Named(key[OperatorOptionPrefix.Length..]) && Named(value))
            {
                operatorOptions[key[OperatorOptionPrefix.Length..]] = value;
            }
        }

        return new AgentSettings(Flag(stored, BuildsKey, fallback.Builds), Flag(stored, ChangesKey, fallback.Changes),
                                 defaults,
                                 new LimitSetting(Number(stored, TimeKey), Number(stored, StepsKey)),
                                 taskOptions,
                                 new LimitSetting(Number(stored, TaskTimeKey), Number(stored, TaskStepsKey)),
                                 operatorOptions,
                                 new LimitSetting(Number(stored, OperatorTimeKey), Number(stored, OperatorStepsKey)));
    }

    private static bool Flag(Dictionary<string, string> stored, string key, bool fallback)
        => stored.TryGetValue(key, out var value) && bool.TryParse(value, out var parsed) ? parsed : fallback;

    private static int? Number(Dictionary<string, string> stored, string key)
        => stored.TryGetValue(key, out var value) && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;

    #endregion

    #region Writing

    /// <summary>
    /// Replaces the settings, which the gate has checked against what the
    /// integration offers.
    /// </summary>
    /// <returns>The settings as they were saved</returns>
    public async ValueTask<AgentSettings> SaveAsync(AgentSettings settings, CancellationToken cancellation = default)
    {
        await _turn.WaitAsync(cancellation);

        try
        {
            await using var database = await databases.CreateDbContextAsync(cancellation);

            var rows = Flatten(settings).ToList();

            // Remove any build/change default overrides (and legacy rows) cleared back to integration defaults.
            var keptDefaultKeys = settings.Defaults.Keys.Select(k => DefaultPrefix + k).ToHashSet(StringComparer.Ordinal);
            var staleDefaultRows = await database.Settings
                                                 .Where(s => s.Key.StartsWith(DefaultPrefix) || s.Key == LegacyDefaultModelKey || s.Key == LegacyDefaultEffortKey)
                                                 .ToListAsync(cancellation);

            foreach (var stale in staleDefaultRows.Where(s => !keptDefaultKeys.Contains(s.Key)))
            {
                database.Settings.Remove(stale);
            }

            // Remove any task option overrides that were cleared back to integration defaults.
            var keptTaskKeys = settings.EffectiveTaskOptions.Keys.Select(k => TaskOptionPrefix + k).ToHashSet(StringComparer.Ordinal);
            var staleTaskRows = await database.Settings.Where(s => s.Key.StartsWith(TaskOptionPrefix)).ToListAsync(cancellation);

            foreach (var stale in staleTaskRows.Where(s => !keptTaskKeys.Contains(s.Key)))
            {
                database.Settings.Remove(stale);
            }

            // and those of the operator's runs, the same way
            var keptOperatorKeys = settings.EffectiveOperatorOptions.Keys.Select(k => OperatorOptionPrefix + k).ToHashSet(StringComparer.Ordinal);
            var staleOperatorRows = await database.Settings.Where(s => s.Key.StartsWith(OperatorOptionPrefix)).ToListAsync(cancellation);

            foreach (var stale in staleOperatorRows.Where(s => !keptOperatorKeys.Contains(s.Key)))
            {
                database.Settings.Remove(stale);
            }

            foreach (var (key, value) in rows)
            {
                var existing = await database.Settings.FindAsync([key], cancellation);

                if (value == null)
                {
                    if (existing != null)
                    {
                        database.Settings.Remove(existing);
                    }
                }
                else if (existing == null)
                {
                    database.Settings.Add(new SettingEntity { Key = key, Value = value });
                }
                else
                {
                    existing.Value = value;
                }
            }

            await database.SaveChangesAsync(cancellation);

            return _current = settings;
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>
    /// Every setting by the key it is stored under, as it is stored - nothing
    /// for a limit left to the agent, whose row is removed.
    /// </summary>
    private static IEnumerable<(string Key, string? Value)> Flatten(AgentSettings settings)
    {
        yield return (BuildsKey, settings.Builds ? "true" : "false");
        yield return (ChangesKey, settings.Changes ? "true" : "false");

        foreach (var (option, value) in settings.Defaults)
        {
            yield return (DefaultPrefix + option, value);
        }

        yield return (TimeKey, Text(settings.Limits.Seconds));
        yield return (StepsKey, Text(settings.Limits.Steps));

        foreach (var (option, value) in settings.EffectiveTaskOptions)
        {
            yield return (TaskOptionPrefix + option, value);
        }

        yield return (TaskTimeKey, Text(settings.EffectiveTaskLimits.Seconds));
        yield return (TaskStepsKey, Text(settings.EffectiveTaskLimits.Steps));

        foreach (var (option, value) in settings.EffectiveOperatorOptions)
        {
            yield return (OperatorOptionPrefix + option, value);
        }

        yield return (OperatorTimeKey, Text(settings.EffectiveOperatorLimits.Seconds));
        yield return (OperatorStepsKey, Text(settings.EffectiveOperatorLimits.Steps));
    }

    private static string? Text(int? number) => number?.ToString(CultureInfo.InvariantCulture);

    #endregion

    #region Names

    /// <summary>
    /// Whether a name may be an option's or a value's: lower case letters,
    /// digits and dashes, as the integration contract names them.
    /// </summary>
    public static bool Named(string? name)
        => name is { Length: > 0 and <= 64 } && name.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_');

    #endregion

}
