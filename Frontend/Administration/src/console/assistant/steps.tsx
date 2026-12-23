import { Fragment, type ReactNode } from 'react';
import { Link } from 'react-router-dom';

import type { AgentStep } from '@genhttp-lambda/kit/api';
import { lambdaPage } from '../context';
import { plural } from '../parts';

/*
 * What the assistant did, in the panel's words: a line per call, as the
 * platform recorded it. Each names the lambda it was about first, since a run
 * may go through a whole installation.
 */

/** What the operator's tools do, as they are said while one is at work. A tool that is not here is said by its name. */
const OPERATOR: Record<string, string> = {
  read_overview: 'Reading the overview',
  read_telemetry: 'Reading the telemetry',
  read_storage: 'Reading what takes up space',
  read_logs: 'Reading the log',
  list_activity: 'Reading the activity',
  list_callers: 'Reading who calls',
  list_lambdas: 'Listing lambdas',
  read_lambda: 'Reading the lambda’s details',
  read_version: 'Reading a version',
  read_editor_key: 'Reading the editor key',
  deploy_lambda: 'Putting the lambda online',
  undeploy_lambda: 'Taking the lambda offline',
  change_tier: 'Changing the tier',
  change_domain: 'Changing the custom domain',
  change_data_limit: 'Changing the data limit',
  change_agent_limit: 'Changing the agent limit',
  block_lambda: 'Blocking the lambda',
  unblock_lambda: 'Unblocking the lambda',
  delete_lambda: 'Deleting the lambda',
  list_problems: 'Listing problems',
  read_problem: 'Reading a problem',
  dismiss_problem: 'Dismissing a problem',
  resolve_problem: 'Resolving a problem',
  list_capabilities: 'Reading the capability rules',
  change_capability_rules: 'Changing the capability rules',
  list_capability_requests: 'Listing capability requests',
  decide_capability: 'Deciding on a capability',
  list_address_blocks: 'Listing blocked addresses',
  remove_address_block: 'Unblocking an address range',
  customize_installation: 'Changing the branding',
  read_guide: 'Reading the platform guide',
  change_guide_section: 'Changing the guide section',
  remove_guide_section: 'Removing the guide section',
  read_agent_settings: 'Reading the agent settings',
  change_agent_settings: 'Changing the agent settings',
  list_agent_runs: 'Listing agent runs',
  read_agent_usage: 'Reading the agent usage',
  read_settings: 'Reading the settings',
  change_settings: 'Changing the settings',
  read_limits: 'Reading the limits',
  change_limits: 'Changing the limits',
  list_integrations: 'Reading the integrations',
  read_usage_report: 'Reading the usage report',
  read_quiet_hours: 'Reading the quiet hours',
  read_optimization: 'Reading the database optimization',
  list_shared_files: 'Listing shared files',
  read_shared_file: 'Reading a shared file',
  write_shared_file: 'Writing a shared file',
  delete_shared_file: 'Deleting a shared file',
};

const CAPABILITIES: Record<string, string> = { database: 'the database', secrets: 'secrets', workspace: 'the workspace' };

const Mono = ({ children }: { children: ReactNode }) => <code className="font-mono text-[12px] text-slate-700 dark:text-slate-300">{children}</code>;

function Files({ names }: Readonly<{ names?: string[] | null }>) {
  const all = names ?? [];
  const shown = all.slice(0, 3);

  return (
    <>
      {shown.map((name, index) => (
        <Fragment key={name}>
          {index > 0 && ', '}
          <Mono>{name}</Mono>
        </Fragment>
      ))}
      {all.length > shown.length && <span className="text-slate-400"> +{all.length - shown.length} more</span>}
    </>
  );
}

const operated = (step: AgentStep) => (
  <>
    {OPERATOR[step.tool ?? ''] ?? <>Running <Mono>{step.tool}</Mono></>}
    {step.data && <> · <Mono>{step.data}</Mono></>}
    {step.version != null && <> · version {step.version}</>}
  </>
);

const written = (step: AgentStep) => (
  <>
    {step.whole ? 'Writing ' : 'Changing '}
    {step.files?.length ? <Files names={step.files} /> : 'the code'}
    {step.removed && step.removed.length > 0 && <>, removing <Files names={step.removed} /></>}
  </>
);

function read(step: AgentStep): ReactNode {
  if (step.files?.[0]) {
    return <>Reading <Mono>{step.files[0]}</Mono></>;
  }

  return step.preview ? 'Reading the draft' : 'Reading the code';
}

function deployed(step: AgentStep): ReactNode {
  if (step.preview) {
    return 'Starting the preview';
  }

  return step.version != null ? <>Putting version {step.version} online</> : 'Putting the lambda online';
}

const requested = (step: AgentStep) => <>Requesting capability <Mono>{step.data ?? 'connectivity'}</Mono></>;

/** What each kind of step is, in the panel's words. */
const SAID: Record<string, (step: AgentStep) => ReactNode> = {
  say: (step) => step.text,
  operator: operated,
  guide: () => 'Reading the platform guide',
  demos: () => 'Reviewing the demos',
  read,
  logs: (step) => (step.preview ? 'Reading the draft’s log' : 'Reading the log'),
  create: () => 'Creating the lambda',
  feature: (step) => (step.done && step.feature ? <>Created draft “{step.feature}”</> : 'Creating a draft'),
  update: (step) => (step.version != null ? 'Marking the draft as up to date' : 'Updating the draft’s notes'),
  merge: () => 'Merging the draft',
  discard: () => 'Discarding the draft',
  write: written,
  check: () => 'Compiling',
  deploy: deployed,
  upload: (step) => <>Saving <Mono>{step.path}</Mono></>,
  delete: (step) => <>Removing <Mono>{step.path}</Mono></>,
  list: () => 'Listing saved files',
  data: (step) => <>Enabling {CAPABILITIES[step.data ?? ''] ?? <Mono>{step.data}</Mono>}</>,
  records: () => 'Reading the database',
  secrets: () => 'Listing the names of the secrets',
  capability: requested,
  connectivity: requested,
  analytics: () => 'Checking analytics',
  source: () => 'Publishing the source code',
  showcase: () => 'Updating the showcase listing',
  attachment: (step) => (step.files?.[0] ? <>Reading attached file <Mono>{step.files[0]}</Mono></> : 'Reading an attached file'),
  file: (step) => (step.files?.[0] ? <>Creating file <Mono>{step.files[0]}</Mono></> : 'Creating a file'),
};

/** What a step is, without the lambda it was about. */
function said(step: AgentStep): ReactNode {
  return SAID[step.kind]?.(step) ?? <>Running <Mono>{step.tool ?? step.kind}</Mono></>;
}

/** How a step went, where there is something to say: what it saved, whether it compiled. */
function outcomeOf(step: AgentStep): string | null {
  if (!step.done || step.problem || step.kind === 'operator') {
    return null;
  }

  const parts: string[] = [];

  if (step.version != null && ['write', 'merge', 'create'].includes(step.kind)) {
    parts.push(`version ${step.version}`);
  }

  if (step.online) {
    // a merge names the draft it came from, and what went online is the lambda
    parts.push(step.preview && step.kind !== 'merge' ? 'preview online' : 'online');
  }

  if (step.errors != null) {
    parts.push(step.errors === 0 ? 'compiles' : plural(step.errors, 'error'));
  }

  if (step.problems != null) {
    parts.push(step.problems === 0 ? 'no errors' : plural(step.problems, 'error'));
  }

  return parts.length > 0 ? parts.join(' · ') : null;
}

/** A lambda by its public key, leading to its page. */
export const LambdaName = ({ name }: { name: string }) => (
  <Link to={lambdaPage(name)} className="font-mono text-[12px] text-accent-600 hover:underline dark:text-accent-400">{name}</Link>
);

/** A step as the log lists it: the lambda it was about, what was done, and how it went. */
export function StepText({ step }: Readonly<{ step: AgentStep }>) {
  const outcome = outcomeOf(step);

  return (
    <>
      {step.lambda && <><LambdaName name={step.lambda} /><span className="text-slate-400"> · </span></>}
      {said(step)}
      {step.feature && step.kind !== 'feature' && step.preview && <span className="text-slate-400"> in draft “{step.feature}”</span>}
      {outcome && <span className="text-slate-400"> · {outcome}</span>}
    </>
  );
}

/** What it is doing now: the newest call that has not answered, or the newest of all. */
export function doing(steps: AgentStep[]): ReactNode {
  const calls = steps.filter((step) => step.kind !== 'say');
  const current = calls.findLast((step) => !step.done) ?? calls.at(-1);

  if (!current) {
    return 'Thinking';
  }

  return <>{said(current)}{current.lambda && <span className="font-normal text-slate-500"> · {current.lambda}</span>}</>;
}
