import { useEffect, useState, type ReactNode } from 'react';

import { ApiError, api, refusedToken, type AdminProblem, type ProblemKind, type ProblemState } from '@genhttp-lambda/kit/api';
import { Dialog } from '@genhttp-lambda/kit/components/Dialog';
import { IconSpinner } from '@genhttp-lambda/kit/components/Icons';

/*
 * What the panel says about problems wherever it names them: in their list,
 * on the page of one, on the dashboard and on a lambda's page.
 */

/** What a problem is about, as a label of a row or a filter. */
export const KINDS: { value: ProblemKind; label: string }[] = [
  { value: 'lambda-build', label: 'Lambda build' },
  { value: 'demo', label: 'Demo' },
  { value: 'job', label: 'Background job' },
  { value: 'usage-report', label: 'Usage report' },
  { value: 'secrets', label: 'Secrets' },
  { value: 'orphaned-data', label: 'Orphaned data' },
];

export const kindLabel = (kind: ProblemKind) => KINDS.find((k) => k.value === kind)?.label ?? kind;

/** What ended a problem, in the words of somebody who did not watch it end. */
const RESOLUTIONS: Record<string, string> = {
  healed: 'Recovered by itself',
  deployed: 'Another version went online',
  offline: 'Taken offline',
  blocked: 'Lambda blocked',
  deleted: 'Lambda deleted',
  operator: 'Resolved by an operator',
  disabled: 'Usage reports switched off',
};

export const resolutionLabel = (resolution?: string | null) => (resolution ? RESOLUTIONS[resolution] ?? resolution : 'Resolved');

/** Where a problem stands, in a word or two: a resolved one by what ended it. */
export function stateLabel(problem: AdminProblem) {
  switch (problem.state) {
    case 'open':
      return 'Open';
    case 'dismissed':
      return 'Dismissed';
    default:
      return resolutionLabel(problem.trail.resolution);
  }
}

/** The note the operator left as they decided, where there is one. */
export function noteOf(problem: AdminProblem) {
  switch (problem.state) {
    case 'dismissed':
      return problem.trail.dismissedNote ?? null;
    case 'resolved':
      return problem.trail.resolvedNote ?? null;
    default:
      return null;
  }
}

/** Where a problem stands, as a chip. */
export function StateChip({ state }: Readonly<{ state: ProblemState }>) {
  const { tone, label } = {
    open: { tone: 'bg-red-500/10 text-red-600 dark:text-red-400', label: 'Open' },
    dismissed: { tone: 'bg-slate-500/10 text-slate-600 dark:text-slate-400', label: 'Dismissed' },
    resolved: { tone: 'bg-emerald-500/10 text-emerald-700 dark:text-emerald-400', label: 'Resolved' },
  }[state];

  return <span className={`inline-flex items-center rounded-full px-2 py-0.5 text-[11px] font-medium ${tone}`}>{label}</span>;
}

/** What a problem is about, as a quiet chip beside its state. */
export function KindChip({ kind }: Readonly<{ kind: ProblemKind }>) {
  return (
    <span className="inline-flex items-center rounded-full border border-slate-200 px-2 py-0.5 text-[11px] text-slate-600 dark:border-ink-700 dark:text-slate-400">
      {kindLabel(kind)}
    </span>
  );
}

/** How often and how widely a problem was seen, in a line. */
export function Seen({ problem }: Readonly<{ problem: AdminProblem }>) {
  const servers = problem.trail.nodes.length;

  return (
    <>
      {problem.occurrences === 1 ? 'Seen once' : `Seen ${problem.occurrences.toLocaleString('en-US')} times`}
      {servers > 1 && <> on {servers} servers</>}
    </>
  );
}

export type Deciding = { problem: AdminProblem; dismiss: boolean } | null;

/**
 * Asks before a problem is dismissed or resolved, says what either means and
 * takes a note for whoever looks at it next - the operator's alone.
 */
export function ProblemDialog({ token, deciding, onClose, onDecided, deny, failed }: Readonly<{
  token: string;
  deciding: Deciding;
  onClose: () => void;
  onDecided: (problem: AdminProblem, dismissed: boolean) => void;
  deny: () => void;
  failed: (message: string) => void;
}>) {
  const [note, setNote] = useState('');
  const [busy, setBusy] = useState(false);

  const open = deciding !== null;

  useEffect(() => {
    if (open) {
      setNote('');
    }
  }, [open, deciding?.problem.id]);

  async function decide() {
    if (!deciding) {
      return;
    }

    setBusy(true);

    try {
      const { problem, dismiss } = deciding;

      onDecided(dismiss ? await api.admin.dismissProblem(token, problem.id, note.trim()) : await api.admin.resolveProblem(token, problem.id, note.trim()), dismiss);
    } catch (error) {
      // the platform's own refusals say what kind they are; the token's do not
      if (refusedToken(error) && !(error as ApiError).kind) {
        deny();
      } else {
        failed(error instanceof ApiError ? error.message : 'Could not save decision.');
      }
    } finally {
      setBusy(false);
    }
  }

  const dismiss = deciding?.dismiss ?? false;

  return (
    <Dialog
      title={dismiss ? 'Dismiss this problem?' : 'Resolve this problem?'}
      open={open}
      onClose={onClose}
      footer={
        <>
          <button type="button" onClick={onClose} className="btn-ghost">Cancel</button>
          <button type="button" onClick={decide} disabled={busy} className="btn-primary">
            {busy && <IconSpinner />}
            {dismiss ? 'Dismiss' : 'Resolve'}
          </button>
        </>
      }
    >
      {deciding && (
        <p className="mb-4 break-words border-l-2 border-slate-300 pl-3 text-sm text-slate-700 dark:border-ink-700 dark:text-slate-300">
          {deciding.problem.summary}
        </p>
      )}

      <p className="text-sm text-slate-600 dark:text-slate-400">
        {dismiss
          ? 'It leaves the counts and stays quiet while it recurs, on any server or release. It still resolves itself once its cause is gone; should it break again after that, a new problem opens.'
          : 'For a cause you fixed by hand. The record is kept as it is; should it happen again, a new problem opens.'}
      </p>

      <label className="mt-4 block text-[13px] font-medium" htmlFor="problem-note">
        Note <span className="font-normal text-slate-500">(optional, seen by operators only)</span>
      </label>
      <textarea
        id="problem-note"
        value={note}
        onChange={(event) => setNote(event.target.value)}
        maxLength={500}
        rows={2}
        placeholder={dismiss ? 'Owner knows, fixing it this week' : 'Restored the key from the backup'}
        className="field mt-1 w-full text-sm"
      />
    </Dialog>
  );
}

/** The buttons that decide about a problem, as far as its state leaves any. */
export function Decisions({ problem, onDecide, className }: Readonly<{ problem: AdminProblem; onDecide: (deciding: Deciding) => void; className: string }>): ReactNode {
  if (problem.state === 'resolved') {
    return null;
  }

  return (
    <>
      {problem.state === 'open' && (
        <button type="button" onClick={() => onDecide({ problem, dismiss: true })} className={`btn-ghost ${className}`}>
          Dismiss…
        </button>
      )}
      <button type="button" onClick={() => onDecide({ problem, dismiss: false })} className={`btn-ghost ${className}`}>
        Resolve…
      </button>
    </>
  );
}
