import { useCallback, useEffect, useState, type ReactNode } from 'react';
import { Link, useSearchParams } from 'react-router-dom';

import { ApiError, api, refusedToken, type AdminProblem, type AdminProblemPage, type ProblemKind, type ProblemState } from '@genhttp-lambda/kit/api';
import { useToast } from '@genhttp-lambda/kit/components/Toast';
import { Ago, Empty, Pills, Section } from '@genhttp-lambda/kit/ui/ui';
import { lambdaPage, type Access } from './context';
import { AllClear, Reading, Select, actionButton } from './parts';
import { Decisions, KINDS, KindChip, ProblemDialog, Seen, StateChip, noteOf, resolutionLabel, type Deciding } from './problems';

type Shown = ProblemState | 'all';

/**
 * What keeps going wrong on the installation, as every server of it saw it -
 * towards an empty inbox.
 *
 * The open problems first, the one seen last at the top: each says what it
 * is about, how often and how widely it was seen, and the two answers - to
 * dismiss what is known and waits for somebody else, or to resolve what was
 * fixed by hand. Dismissed and resolved ones are a pill away, to look at
 * again; a row opens the problem with all that was seen of it. Narrowed by
 * kind, and to one lambda by `?lambda=`, which a lambda's page links to.
 */
export function ProblemsSection({ access }: Readonly<{ access: Access }>) {
  const { token, deny, changed } = access;

  const toast = useToast();
  const [params, setParams] = useSearchParams();

  const state = (params.get('state') ?? 'open') as Shown;
  const kind = (params.get('kind') ?? '') as ProblemKind | '';
  const lambda = params.get('lambda') ?? '';
  const page = Math.max(1, Number(params.get('page')) || 1);

  const [listing, setListing] = useState<AdminProblemPage | null>(null);
  const [failure, setFailure] = useState<string | null>(null);
  const [deciding, setDeciding] = useState<Deciding>(null);

  const key = params.toString();

  const load = useCallback(async () => {
    try {
      setListing(await api.admin.problems(token, { state, kind, lambda, page }));
      setFailure(null);
    } catch (error) {
      if (refusedToken(error)) {
        deny();
      } else {
        setFailure(error instanceof ApiError ? error.message : 'Could not load problems.');
      }
    }
    // the query is the address, which the key says in full
  }, [token, deny, key]);

  useEffect(() => {
    load();
  }, [load]);

  /** Narrows the list, from its first page. */
  const narrow = (name: string, value: string) =>
    setParams((current) => {
      const next = new URLSearchParams(current);

      // open is what the list shows unless told otherwise
      if (value === '' || (name === 'state' && value === 'open')) {
        next.delete(name);
      } else {
        next.set(name, value);
      }

      next.delete('page');

      return next;
    }, { replace: true });

  const turn = (to: number) =>
    setParams((current) => {
      const next = new URLSearchParams(current);

      if (to <= 1) {
        next.delete('page');
      } else {
        next.set('page', String(to));
      }

      return next;
    });

  const counts = listing?.counts;
  const counted = (label: string, n?: number) => (n ? <>{label} <span className="ml-0.5 tabular-nums opacity-70">{n.toLocaleString('en-US')}</span></> : label);

  const problems = listing?.problems ?? [];

  let shown: ReactNode;

  if (listing === null) {
    shown = <Reading what="problems" failure={failure} />;
  } else if (problems.length > 0) {
    shown = (
      <ul className="surface divide-y divide-grey-300 dark:divide-ink-800">
        {problems.map((problem) => <ProblemRow key={problem.id} problem={problem} withState={state !== 'open'} onDecide={setDeciding} />)}
      </ul>
    );
  } else if (state === 'open' && kind === '' && lambda === '') {
    shown = <AllClear>No open problems. Builds, demos, background jobs, the usage report and secrets are all working.</AllClear>;
  } else {
    shown = <Empty>{NOTHING[state]}</Empty>;
  }

  return (
    <Section
      title="Problems"
      hint="What keeps going wrong on this installation, as every server saw it. Open problems are counted on the dashboard; dismissed ones stay quiet until their cause is gone."
      pills={
        <Pills<Shown>
          label="State"
          value={state}
          onChange={(value) => narrow('state', value)}
          options={[
            { value: 'open', label: counted('Open', counts?.open) },
            { value: 'dismissed', label: counted('Dismissed', counts?.dismissed) },
            { value: 'resolved', label: counted('Resolved', counts?.resolved) },
            { value: 'all', label: 'All' },
          ]}
        />
      }
      actions={
        <Select<ProblemKind | ''>
          label="Kind"
          value={kind}
          options={[{ value: '', label: 'All kinds' }, ...KINDS]}
          onChange={(value) => narrow('kind', value)}
        />
      }
    >
      {lambda !== '' && (
        <p className="mb-4 flex flex-wrap items-center gap-2 text-[13px] text-slate-600 dark:text-slate-400">
          Of the lambda
          <Link to={lambdaPage(lambda)} className="font-mono text-accent-600 hover:underline dark:text-accent-400">{lambda}</Link>
          <button type="button" onClick={() => narrow('lambda', '')} className="btn-ghost !px-2 !py-0.5 text-xs">Show all</button>
        </p>
      )}

      {shown}

      {listing !== null && listing.pages > 1 && (
        <div className="mt-4 flex items-center justify-between text-sm">
          <button type="button" onClick={() => turn(listing.page - 1)} disabled={listing.page <= 1} className="btn-ghost">
            Previous
          </button>
          <span className="text-slate-500">
            Page {listing.page} of {listing.pages}
          </span>
          <button type="button" onClick={() => turn(listing.page + 1)} disabled={listing.page >= listing.pages} className="btn-ghost">
            Next
          </button>
        </div>
      )}

      <ProblemDialog
        token={token}
        deciding={deciding}
        onClose={() => setDeciding(null)}
        onDecided={(_, dismissed) => {
          toast(dismissed ? 'Dismissed the problem.' : 'Resolved the problem.', 'success');
          setDeciding(null);
          changed();
          load();
        }}
        deny={deny}
        failed={(message) => toast(message, 'error')}
      />
    </Section>
  );
}

/** What the list says where nothing matches, by the state it shows. */
const NOTHING: Record<Shown, string> = {
  open: 'No open problems match.',
  dismissed: 'Nothing dismissed matches.',
  resolved: 'No problems match.',
  all: 'No problems match.',
};

/**
 * One problem in the list: what it is about and of which lambda, what it
 * says, how often and how widely it was seen, what became of it, and the
 * answers its state leaves.
 */
function ProblemRow({ problem, withState, onDecide }: Readonly<{ problem: AdminProblem; withState: boolean; onDecide: (deciding: Deciding) => void }>) {
  const { lambda } = problem;
  const note = noteOf(problem);

  return (
    <li className="flex flex-wrap items-start gap-x-4 gap-y-2 px-4 py-3">
      <div className="min-w-0 flex-1 basis-72">
        <p className="flex flex-wrap items-center gap-1.5">
          {withState && <StateChip state={problem.state} />}
          <KindChip kind={problem.kind} />
          {lambda?.deleted && <span className="font-mono text-[13px] text-slate-500" title="This lambda was deleted">{lambda.publicKey}</span>}
          {lambda && !lambda.deleted && (
            <Link to={lambdaPage(lambda.publicKey)} className="font-mono text-[13px] text-accent-600 hover:underline dark:text-accent-400">
              {lambda.publicKey}
            </Link>
          )}
        </p>

        {/* the whole of it, and all that was said, is on its page */}
        <Link to={`/admin/problems/${problem.id}`} title={problem.summary} className="mt-1 line-clamp-2 break-words text-sm text-ink-900 hover:underline dark:text-slate-100">
          {problem.summary}
        </Link>

        <p className="mt-1 text-[12px] text-slate-500">
          <Seen problem={problem} />, last <Ago at={problem.lastSeen} />
          {problem.state === 'dismissed' && problem.trail.dismissed && <> · dismissed <Ago at={problem.trail.dismissed} /></>}
          {problem.state === 'resolved' && <> · {resolutionLabel(problem.trail.resolution).toLowerCase()} {problem.trail.resolved && <Ago at={problem.trail.resolved} />}</>}
        </p>

        {note && <p className="mt-0.5 break-words text-[12px] text-slate-500">Note: “{note}”</p>}
      </div>

      <div className="flex shrink-0 gap-1.5">
        <Decisions problem={problem} onDecide={onDecide} className={actionButton} />
      </div>
    </li>
  );
}
