import type { AssistantChange } from '@genhttp-lambda/kit/api';
import { LambdaName } from './steps';

const SETTINGS: Record<string, string> = {
  analytics: 'switched analytics on',
  source: 'published the source code',
  showcase: 'changed the showcase listing',
  view: 'changed the editor view',
  files: 'changed saved files',
};

/** One thing a run did besides code, in words: a capability by its id. */
function setting(what: string): string {
  if (what.startsWith('requested:')) {
    return `requested ${what.slice('requested:'.length)}`;
  }

  return SETTINGS[what] ?? `enabled ${what}`;
}

function linesOf(change: AssistantChange): string[] {
  const lines: string[] = [];

  if (change.created) {
    lines.push('created');
  }

  if (change.saved != null && change.saved === change.online) {
    lines.push(`version ${change.saved} saved and put online`);
  } else {
    if (change.saved != null) lines.push(`version ${change.saved} saved`);
    if (change.online != null) lines.push(`version ${change.online} put online`);
  }

  for (const draft of change.drafts) {
    lines.push(`draft “${draft}” left open`);
  }

  return [...lines, ...change.settings.map(setting)];
}

/**
 * What a run changed, lambda by lambda, by the platform's records: what the
 * operator checks the assistant's own account against.
 */
export function Changes({ changes }: Readonly<{ changes: AssistantChange[] }>) {
  if (changes.length === 0) {
    return null;
  }

  return (
    <div className="border-t border-slate-200 px-4 py-3 dark:border-ink-800">
      <p className="text-xs font-medium uppercase tracking-wide text-slate-500">Changed lambdas</p>
      <ul className="mt-2 space-y-1.5 text-[13px]">
        {changes.map((change) => (
          <li key={change.lambda} className="flex flex-wrap items-baseline gap-x-3 gap-y-0.5">
            <LambdaName name={change.lambda} />
            <span className="min-w-0 break-words text-slate-600 dark:text-slate-400">{linesOf(change).join(', ')}</span>
          </li>
        ))}
      </ul>
    </div>
  );
}
