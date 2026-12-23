import { useCallback, useEffect, useState } from 'react';

import {
  ApiError,
  refusedToken,
  api,
  type AdminAgentChange,
  type AdminAgentOption,
  type AdminAgentRun,
  type AdminAgentSettings,
  type AgentLimits,
  type AgentRunner,
  type AgentUsage,
} from '@genhttp-lambda/kit/api';
import { IconSpinner } from '@genhttp-lambda/kit/components/Icons';
import { useToast } from '@genhttp-lambda/kit/components/Toast';
import { Section } from '@genhttp-lambda/kit/ui/ui';
import type { Access } from './context';
import { bytes, Card, count, duration, Fact, Facts, More, plural, Reading, Setting, since } from './parts';

const ENDINGS: Record<string, string> = {
  completed: 'completed',
  asked: 'asked a question',
  declined: 'declined',
  cancelled: 'stopped',
  'timed-out': 'timed out',
  'out-of-steps': 'step limit reached',
  'sign-in-failed': 'authentication failed',
  failed: 'failed',
  lost: 'lost',
};

/**
 * What the operator decides about the agent and how it was used: whether it
 * builds and changes apps here, the default options and limits for build/change
 * runs and app tasks, its runs and what they took. What it is, can do and sends
 * where is its card under Integrations.
 *
 * The options are the agent integration's own - a model and an effort for
 * Claude Code, anything for another - so the section draws whatever it has.
 */
export function AgentSection({ access }: { access: Access }) {
  const { token, deny } = access;

  const toast = useToast();

  const [agent, setAgent] = useState<AdminAgentSettings | null>(null);
  const [runner, setRunner] = useState<AgentRunner | null>(null);
  const [usage, setUsage] = useState<AgentUsage | null>(null);
  const [runs, setRuns] = useState<AdminAgentRun[] | null>(null);
  const [saving, setSaving] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  const fail = useCallback((problem: unknown, fallback: string) => {
    if (refusedToken(problem)) {
      deny();
    } else {
      setError(fallback);
    }
  }, [deny]);

  useEffect(() => {
    api.admin.agent(token)
      .then((read) => {
        setAgent(read);
        setRunner(read.runner ?? null);
      })
      .catch((problem) => fail(problem, 'Could not load build agent settings.'));

    // the figures are their own, and a section without them still works
    api.admin.agentUsage(token).then(setUsage).catch(() => setUsage(null));
    api.admin.agentRuns(token).then(setRuns).catch(() => setRuns(null));
  }, [token, fail]);

  async function save(what: string, change: AdminAgentChange, said: string) {
    if (agent === null || saving !== null) return;

    setSaving(what);

    try {
      // the answer to a change leaves the agent system out: it was not asked again
      setAgent(await api.admin.saveAgent(token, change));
      toast(said, 'success');
    } catch (problem) {
      if (refusedToken(problem)) {
        deny();
      } else {
        toast(problem instanceof ApiError ? problem.message : 'Could not save build agent settings.', 'error');
      }
    } finally {
      setSaving(null);
    }
  }

  const options = agent?.options ?? [];
  const hasRunSettings = options.length > 0 || Boolean(agent?.limitSupport && (agent.limitSupport.time || agent.limitSupport.steps));

  return (
    <Section
      title="Build agent"
      hint="Controls whether the built-in agent can build and edit apps, the options and limits of its runs and of the Assistant's, and app-task settings. Changes apply to new requests without interrupting running jobs."
    >
      {agent === null ? (
        <Reading what="build agent settings" failure={error} />
      ) : (
        <div className="space-y-6">
          <Status agent={agent} runner={runner} />

          <div className="space-y-3">
            <Setting
              id="agent-builds"
              title="Allow building new apps on /build"
              on={agent.builds}
              saving={saving === 'builds'}
              onToggle={() => save('builds', { builds: !agent.builds },
                agent.builds ? 'Built-in app creation disabled.' : 'Built-in app creation enabled.')}
            >
              {agent.builds
                ? 'Visitors can describe an app on /build and have the built-in agent create it.'
                : 'Disabled. The /build page guides visitors to connect their own MCP agent instead.'}
            </Setting>

            <Setting
              id="agent-changes"
              title="Allow editing existing apps with the built-in agent"
              on={agent.changes}
              saving={saving === 'changes'}
              onToggle={() => save('changes', { changes: !agent.changes },
                agent.changes ? 'Built-in agent changes disabled.' : 'Built-in agent changes enabled.')}
            >
              {agent.changes
                ? 'Owners can chat with the built-in agent on /build and in the editor’s Change section.'
                : 'Disabled. Both /build and the Change section guide owners to use their own MCP agent.'}
            </Setting>
          </div>

          {hasRunSettings && (
            <RunSettingsCard
              title="Build & change runs"
              hint="Controls the default options and per-run limits for building and editing apps."
              name="Build agent"
              button="Save build settings"
              agent={agent}
              options={options}
              chosen={agent.defaults}
              limits={agent.limits}
              saving={saving === 'build'}
              onSave={(defaults, limits) => save('build', { defaults, limits }, 'Build & change settings saved.')}
            />
          )}

          {hasRunSettings && agent.assistant && (
            <RunSettingsCard
              title="Assistant runs"
              hint="Controls the options and per-run limits of the Assistant of this panel, apart from those of visitors and owners."
              name="Assistant"
              button="Save assistant settings"
              agent={agent}
              options={options}
              chosen={agent.operatorOptions}
              limits={agent.operatorLimits}
              saving={saving === 'operator'}
              onSave={(operatorOptions, operatorLimits) => save('operator', { operatorOptions, operatorLimits }, 'Assistant settings saved.')}
            />
          )}

          {agent.taskSupport?.available && (
            <TaskSettingsCard
              agent={agent}
              options={options}
              saving={saving === 'tasks'}
              onSave={(taskOptions, taskLimits) => save('tasks', { taskOptions, taskLimits }, 'App task settings saved.')}
            />
          )}

          <UsageCard usage={usage} options={options} />

          <RunsCard runs={runs} />
        </div>
      )}
    </Section>
  );
}

/* ------------------------------------------------------------ the agent system */

/**
 * Which agent it is and whether it answers, this installation's runs now, and
 * the builds allowed per day. What else it says of itself is under Integrations.
 */
function Status({ agent, runner }: { agent: AdminAgentSettings; runner: AgentRunner | null }) {
  const bad = 'text-red-600 dark:text-red-400';

  return (
    <Card title="Agent status" more={agent.agent ? { to: '/admin/integrations', label: 'Provider details' } : undefined}>
      <Facts>
        <Fact label="Provider">
          {agent.agent ? (
            <>
              {agent.agent.agent}
              {agent.agent.vendor && <span className="text-slate-500"> · {agent.agent.vendor}</span>}
            </>
          ) : (
            <span className={bad}>Not configured (LAMBDA_AGENT_URL is unset)</span>
          )}
        </Fact>

        {agent.agent && (
          <Fact label="Connection">
            {runner?.reachable ? 'Online' : <span className={bad}>Unreachable</span>}
          </Fact>
        )}

        {runner?.reachable && (
          <Fact label="Active runs">
            {runner.running} running · {runner.queued} queued
          </Fact>
        )}

        <Fact label="Daily allowance">
          <span className="inline-flex flex-wrap items-center gap-x-2">
            {agent.perDay} per IP / day
            <More to="/admin/limits">Limits</More>
          </span>
        </Fact>
      </Facts>
    </Card>
  );
}

/* ------------------------------------------------------------ runs, and what they may take */

/** A limit as the form holds it: minutes or steps as typed, empty for the agent's default. */
const shown = (value: number | null | undefined, unit: 'minutes' | 'steps') =>
  value == null ? '' : unit === 'minutes' ? String(Math.round(value / 60)) : String(value);

const read = (text: string, unit: 'minutes' | 'steps'): number | null | undefined => {
  if (text.trim() === '') return null;
  const number = Number(text);
  if (!Number.isInteger(number) || number < 0) return undefined;
  return unit === 'minutes' ? number * 60 : number;
};

/**
 * Default provider options and per-run limits of one kind of run: building
 * and editing apps, or the operator's own. Leaving an entry empty uses the
 * integration's own default; entering 0 for a limit removes it.
 */
function RunSettingsCard({ title, hint, name, button, agent, options, chosen, limits, saving, onSave }: Readonly<{
  title: string;
  hint: string;
  /** Whose options these are, for whoever hears the fields rather than sees the card. */
  name: string;
  button: string;
  agent: AdminAgentSettings;
  options: AdminAgentOption[];
  /** What the operator chose: an option left out is the integration's default. */
  chosen?: Record<string, string> | null;
  limits?: AgentLimits | null;
  saving: boolean;
  onSave: (chosen: Record<string, string | null>, limits?: AgentLimits) => void;
}>) {
  const support = agent.limitSupport;
  const hasLimits = Boolean(support && (support.time || support.steps));

  const initialOptions = () => {
    const result: Record<string, string> = {};
    for (const option of options) {
      result[option.name] = chosen?.[option.name] ?? '';
    }
    return result;
  };

  const initialLimits = () => ({
    time: shown(limits?.seconds, 'minutes'),
    steps: shown(limits?.steps, 'steps'),
  });

  const [optDraft, setOptDraft] = useState<Record<string, string>>(initialOptions);
  const [limDraft, setLimDraft] = useState(initialLimits);

  // read again when these settings change - not when another card saves
  const savedKey = JSON.stringify([chosen, limits, options.map((o) => o.name)]);
  useEffect(() => {
    setOptDraft(initialOptions());
    setLimDraft(initialLimits());
  }, [savedKey]); // eslint-disable-line react-hooks/exhaustive-deps

  // a field left as it was keeps what was saved to the second, which minutes would round
  const kept = initialLimits();
  const parsedTime = limDraft.time === kept.time ? (limits?.seconds ?? null) : read(limDraft.time, 'minutes');
  const parsedSteps = read(limDraft.steps, 'steps');

  const valid = !hasLimits || (parsedTime !== undefined && parsedSteps !== undefined);
  const dirty = JSON.stringify(optDraft) !== JSON.stringify(initialOptions())
    || (hasLimits && JSON.stringify(limDraft) !== JSON.stringify(kept));

  const defaultLabel = (option: AdminAgentOption) => {
    const match = option.values.find((v) => v.name === option.default);
    return `Integration default (${match?.label ?? option.default})`;
  };

  const defaultsHint = hasLimits && support
    ? ` Leave a limit empty to use the integration default (${support.defaultSeconds ? duration(support.defaultSeconds) : 'no time limit'}${
        support.steps ? `, ${support.defaultSteps ? plural(support.defaultSteps, 'step') : 'no step limit'}` : ''
      }), or enter 0 for no limit.`
    : '';

  return (
    <Card
      title={title}
      hint={`${hint} Leave entries empty to use the integration default.${defaultsHint}`}
    >
      <form
        onSubmit={(event) => {
          event.preventDefault();
          if (!valid || !dirty) return;
          const nextDefaults: Record<string, string | null> = {};
          for (const option of options) {
            const val = optDraft[option.name]?.trim() ?? '';
            nextDefaults[option.name] = val === '' ? '' : val;
          }
          onSave(nextDefaults, hasLimits ? { seconds: parsedTime ?? null, steps: parsedSteps ?? null } : undefined);
        }}
        className="space-y-4"
      >
        {options.length > 0 && (
          <div className="grid gap-4 sm:grid-cols-2">
            {options.map((option) => (
              <label key={option.name} className="block text-[13px]">
                <span className="text-slate-500">{option.label}</span>
                <select
                  aria-label={`${name} ${option.label}`}
                  value={optDraft[option.name] ?? ''}
                  disabled={saving}
                  onChange={(event) => setOptDraft((was) => ({ ...was, [option.name]: event.target.value }))}
                  className="field mt-1 w-full py-1.5 text-[13px]"
                >
                  <option value="">{defaultLabel(option)}</option>
                  {option.values.map((v) => (
                    <option key={v.name} value={v.name}>{v.label}</option>
                  ))}
                </select>
              </label>
            ))}
          </div>
        )}

        {hasLimits && support && (
          <div className="grid gap-4 sm:grid-cols-2">
            {support.time && (
              <label className="block text-[13px]">
                <span className="text-slate-500">Maximum time</span>
                <span className="mt-1 flex items-center gap-2">
                  <input
                    type="number"
                    min={0}
                    inputMode="numeric"
                    value={limDraft.time}
                    disabled={saving}
                    placeholder={support.defaultSeconds ? String(Math.round(support.defaultSeconds / 60)) : 'Default'}
                    onChange={(event) => setLimDraft((was) => ({ ...was, time: event.target.value }))}
                    className="field w-28 py-1 text-[13px]"
                  />
                  <span className="text-xs text-slate-500">minutes</span>
                </span>
              </label>
            )}
            {support.steps && (
              <label className="block text-[13px]">
                <span className="text-slate-500">Maximum steps</span>
                <span className="mt-1 flex items-center gap-2">
                  <input
                    type="number"
                    min={0}
                    inputMode="numeric"
                    value={limDraft.steps}
                    disabled={saving}
                    placeholder={support.defaultSteps ? String(support.defaultSteps) : 'Default'}
                    onChange={(event) => setLimDraft((was) => ({ ...was, steps: event.target.value }))}
                    className="field w-28 py-1 text-[13px]"
                  />
                  <span className="text-xs text-slate-500">steps</span>
                </span>
              </label>
            )}
          </div>
        )}

        <div className="flex flex-wrap items-center gap-3">
          <button type="submit" disabled={!dirty || !valid || saving} className="btn-primary !px-4 !py-1.5 text-[13px]">
            {saving && <IconSpinner className="h-3.5 w-3.5" />}
            {button}
          </button>
          {!valid && <span className="text-xs text-red-600 dark:text-red-400">Enter a whole number (0 or higher), or leave empty for the default.</span>}
        </div>
      </form>
    </Card>
  );
}

/* ------------------------------------------------------------ app tasks */

const readTaskLimit = (text: string): number | null | undefined => {
  if (text.trim() === '') return null;
  const number = Number(text);
  if (!Number.isInteger(number) || number < 1) return undefined;
  return number;
};

/**
 * Default provider options and upper limits for the built-in `agent` capability
 * used by deployed lambdas. Leaving an entry empty uses the integration's own
 * task default (e.g. Sonnet at medium effort for Claude Code).
 */
function TaskSettingsCard({ agent, options, saving, onSave }: {
  agent: AdminAgentSettings;
  options: AdminAgentOption[];
  saving: boolean;
  onSave: (taskOptions: Record<string, string | null>, taskLimits: AgentLimits) => void;
}) {
  const support = agent.taskSupport!;

  const initialOptions = () => {
    const result: Record<string, string> = {};
    for (const option of options) {
      result[option.name] = agent.taskOptions?.[option.name] ?? '';
    }
    return result;
  };

  const initialLimits = () => ({
    seconds: agent.taskLimits?.seconds == null ? '' : String(agent.taskLimits.seconds),
    steps: agent.taskLimits?.steps == null ? '' : String(agent.taskLimits.steps),
  });

  const [optDraft, setOptDraft] = useState<Record<string, string>>(initialOptions);
  const [limDraft, setLimDraft] = useState(initialLimits);

  const savedKey = JSON.stringify([agent.taskOptions, agent.taskLimits, options.map((o) => o.name)]);
  useEffect(() => {
    setOptDraft(initialOptions());
    setLimDraft(initialLimits());
  }, [savedKey]); // eslint-disable-line react-hooks/exhaustive-deps

  const parsedSeconds = readTaskLimit(limDraft.seconds);
  const parsedSteps = readTaskLimit(limDraft.steps);
  const valid = parsedSeconds !== undefined && parsedSteps !== undefined;
  const dirty = JSON.stringify(optDraft) !== JSON.stringify(initialOptions())
    || JSON.stringify(limDraft) !== JSON.stringify(initialLimits());

  const defaultLabel = (option: AdminAgentOption) => {
    const def = support.defaultOptions?.[option.name];
    if (!def) return 'Integration default';
    const match = option.values.find((v) => v.name === def);
    return `Integration default (${match?.label ?? def})`;
  };

  const defaultsHint = `Integration task defaults: ${support.limits.defaultSeconds ? duration(support.limits.defaultSeconds) : 'no time cap'}${
    support.limits.steps ? ` and ${support.limits.defaultSteps ? plural(support.limits.defaultSteps, 'turn') : 'no turn cap'}` : ''
  }.`;

  return (
    <Card
      title="App tasks (agent capability)"
      hint={`Controls the defaults and upper limits for tasks executed by deployed lambdas using the built-in agent capability. Leave entries empty to use the integration default. ${defaultsHint}`}
    >
      <form
        onSubmit={(event) => {
          event.preventDefault();
          if (!valid || !dirty) return;
          const nextOptions: Record<string, string | null> = {};
          for (const option of options) {
            const val = optDraft[option.name]?.trim() ?? '';
            nextOptions[option.name] = val === '' ? '' : val;
          }
          onSave(nextOptions, { seconds: parsedSeconds ?? null, steps: parsedSteps ?? null });
        }}
        className="space-y-4"
      >
        {options.length > 0 && (
          <div className="grid gap-4 sm:grid-cols-2">
            {options.map((option) => (
              <label key={option.name} className="block text-[13px]">
                <span className="text-slate-500">{option.label}</span>
                <select
                  aria-label={`App task ${option.label}`}
                  value={optDraft[option.name] ?? ''}
                  disabled={saving}
                  onChange={(event) => setOptDraft((was) => ({ ...was, [option.name]: event.target.value }))}
                  className="field mt-1 w-full py-1.5 text-[13px]"
                >
                  <option value="">{defaultLabel(option)}</option>
                  {option.values.map((v) => (
                    <option key={v.name} value={v.name}>{v.label}</option>
                  ))}
                </select>
              </label>
            ))}
          </div>
        )}

        {(support.limits.time || support.limits.steps) && (
          <div className="grid gap-4 sm:grid-cols-2">
            {support.limits.time && (
              <label className="block text-[13px]">
                <span className="text-slate-500">Maximum timeout</span>
                <span className="mt-1 flex items-center gap-2">
                  <input
                    type="number"
                    min={1}
                    inputMode="numeric"
                    value={limDraft.seconds}
                    disabled={saving}
                    placeholder={support.limits.defaultSeconds ? String(support.limits.defaultSeconds) : 'Default'}
                    onChange={(event) => setLimDraft((was) => ({ ...was, seconds: event.target.value }))}
                    className="field w-28 py-1 text-[13px]"
                  />
                  <span className="text-xs text-slate-500">seconds</span>
                </span>
              </label>
            )}
            {support.limits.steps && (
              <label className="block text-[13px]">
                <span className="text-slate-500">Maximum turns</span>
                <span className="mt-1 flex items-center gap-2">
                  <input
                    type="number"
                    min={1}
                    inputMode="numeric"
                    value={limDraft.steps}
                    disabled={saving}
                    placeholder={support.limits.defaultSteps ? String(support.limits.defaultSteps) : 'Default'}
                    onChange={(event) => setLimDraft((was) => ({ ...was, steps: event.target.value }))}
                    className="field w-28 py-1 text-[13px]"
                  />
                  <span className="text-xs text-slate-500">turns</span>
                </span>
              </label>
            )}
          </div>
        )}

        <div className="flex flex-wrap items-center gap-3">
          <button type="submit" disabled={!dirty || !valid || saving} className="btn-primary !px-4 !py-1.5 text-[13px]">
            {saving && <IconSpinner className="h-3.5 w-3.5" />}
            Save app task settings
          </button>
          {!valid && <span className="text-xs text-red-600 dark:text-red-400">Enter a positive whole number, or leave empty for the default.</span>}
        </div>
      </form>
    </Card>
  );
}

/* ------------------------------------------------------------ how it was used */

/** How long a run worked: seconds while it is under a minute, which most answers are. */
const took = (seconds: number) => (seconds < 60 ? `${Math.round(seconds)}s` : duration(seconds));

/** Runs and their time, in all and by each value of each option - never what they were about. */
function UsageCard({ usage, options }: { usage: AgentUsage | null; options: AdminAgentOption[] }) {
  if (!usage) {
    return null;
  }

  const labelOf = (option: string, value: string) =>
    options.find((o) => o.name === option)?.values.find((v) => v.name === value)?.label ?? value;

  return (
    <Card title={`Usage (last ${plural(usage.days, 'day')})`} flush>
      <div className="p-4">
        <Facts>
          <Fact label="Total runs">{count(usage.runs)}</Fact>
          <Fact label="New apps">{count(usage.builds)}</Fact>
          <Fact label="Total time">{took(usage.seconds)}</Fact>
        </Facts>
      </div>

      {usage.operator && (
        <div className="border-t border-grey-300 p-4 dark:border-ink-800">
          <p className="mb-2 text-xs font-medium uppercase tracking-wide text-slate-500">Assistant (your own runs, not counted above)</p>
          <Facts>
            <Fact label="Runs">{count(usage.operator.runs)}</Fact>
            <Fact label="Total time">{took(usage.operator.seconds)}</Fact>
            {usage.operator.inputTokens != null && (
              <Fact label="Tokens">{count(usage.operator.inputTokens)} in · {count(usage.operator.outputTokens ?? 0)} out</Fact>
            )}
          </Facts>
        </div>
      )}

      {usage.tasks && (
        <div className="border-t border-grey-300 p-4 dark:border-ink-800">
          <p className="mb-2 text-xs font-medium uppercase tracking-wide text-slate-500">App tasks (aggregate)</p>
          <Facts>
            <Fact label="Queries">{count(usage.tasks.queries)}</Fact>
            <Fact label="Completed">{count(usage.tasks.completed)}</Fact>
            <Fact label="Failed">{count(usage.tasks.failed)}</Fact>
            <Fact label="Active lambdas">{count(usage.tasks.lambdas)}</Fact>
            <Fact label="Task time">{took(usage.tasks.seconds)}</Fact>
          </Facts>
        </div>
      )}

      {usage.options.length > 0 && (
        <table className="w-full border-t border-grey-300 text-[13px] dark:border-ink-800">
          <thead className="text-left text-xs text-slate-500">
            <tr className="border-b border-grey-300 dark:border-ink-800">
              <th className="px-4 py-2 font-medium">Option</th>
              <th className="px-4 py-2 text-right font-medium">Runs</th>
              <th className="px-4 py-2 text-right font-medium">Total time</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-grey-300 dark:divide-ink-800">
            {[...usage.options]
              .sort((a, b) => order(options, a.option) - order(options, b.option))
              .flatMap((option) =>
              option.values.map((value) => (
                <tr key={`${option.option}-${value.value}`}>
                  <td className="px-4 py-2">
                    <span className="text-slate-500">{options.find((o) => o.name === option.option)?.label ?? option.option}: </span>
                    {labelOf(option.option, value.value)}
                  </td>
                  <td className="px-4 py-2 text-right tabular-nums">{count(value.runs)}</td>
                  <td className="px-4 py-2 text-right tabular-nums">{took(value.seconds)}</td>
                </tr>
              )),
            )}
          </tbody>
        </table>
      )}
    </Card>
  );
}

/** Where an option is in the agent's list; one it no longer has goes last. */
const order = (options: AdminAgentOption[], name: string) => {
  const at = options.findIndex((o) => o.name === name);
  return at < 0 ? options.length : at;
};

/** The newest runs, for looking into one that went wrong: what was asked is in the log as well. */
function RunsCard({ runs }: { runs: AdminAgentRun[] | null }) {
  if (!runs || runs.length === 0) {
    return null;
  }

  return (
    <Card title="Recent runs" hint="Retained temporarily for troubleshooting. Attached and returned files can be opened directly." flush>
      <ul className="divide-y divide-grey-300 dark:divide-ink-800">
        {runs.map((run) => (
          <li key={`${run.ref}-${run.created}`} className="px-4 py-3 text-[13px]">
            <div className="flex flex-wrap items-baseline gap-x-3 gap-y-1">
              <span className="font-medium">{run.kind === 'build' ? 'Build' : 'Change'}</span>
              <span className="font-mono text-[12px] text-slate-400" title="The start of its id, as the log names it">{run.ref}</span>
              {run.lambda && <span className="font-mono text-[12px]">{run.lambda}</span>}
              <span className={run.ending && !['completed', 'asked'].includes(run.ending) ? 'text-amber-600 dark:text-amber-400' : 'text-slate-500'}>
                {run.ending ? (ENDINGS[run.ending] ?? run.ending) : run.state}
              </span>
              <span className="text-slate-500">{since(run.created)} ago</span>
              {run.seconds != null && run.seconds > 0 && <span className="text-slate-500">{took(run.seconds)}</span>}
              {run.options && Object.keys(run.options).length > 0 && (
                <span className="font-mono text-[12px] text-slate-500">{Object.values(run.options).join(' · ')}</span>
              )}
              {(run.inputTokens != null || run.cost != null) && (
                <span className="text-slate-500">
                  {run.inputTokens != null && `${count(run.inputTokens)} in`}
                  {run.outputTokens != null && ` · ${count(run.outputTokens)} out`}
                  {run.cost != null && ` · ${run.cost.toFixed(2)} ${run.currency ?? ''}`}
                </span>
              )}
            </div>

            <p className="mt-1 line-clamp-2 text-slate-600 dark:text-slate-400" title={run.prompt}>{run.prompt}</p>

            {run.detail && <p className="mt-1 break-words font-mono text-xs text-slate-500">{run.detail}</p>}

            {[...(run.attachments ?? []), ...(run.files ?? [])].length > 0 && (
              <p className="mt-1 flex flex-wrap gap-x-3 text-xs">
                {(run.attachments ?? []).map((file) => (
                  <a key={file.id} href={api.attachments.url(file.id)} target="_blank" rel="noreferrer" className="text-accent-600 hover:underline dark:text-accent-400">
                    sent: {file.name} ({bytes(file.size)})
                  </a>
                ))}
                {(run.files ?? []).map((file) => (
                  <a key={file.id} href={api.attachments.url(file.id)} target="_blank" rel="noreferrer" className="text-accent-600 hover:underline dark:text-accent-400">
                    handed back: {file.name} ({bytes(file.size)})
                  </a>
                ))}
              </p>
            )}
          </li>
        ))}
      </ul>
    </Card>
  );
}
