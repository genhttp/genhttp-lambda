import { useCallback, useEffect, useState } from 'react';
import { Link } from 'react-router-dom';

import { ApiError, api, refusedToken, type AdminProblem, type ProblemDiagnostic } from '@genhttp-lambda/kit/api';
import { IconChevronLeft, IconSpark } from '@genhttp-lambda/kit/components/Icons';
import { useToast } from '@genhttp-lambda/kit/components/Toast';
import { Ago } from '@genhttp-lambda/kit/ui/ui';
import { askAboutProblem } from './assistant/asking';
import { lambdaPage, type Access } from './context';
import { Action, Actions, Card, Fact, Facts, Reading, actionButton, count } from './parts';
import { Decisions, ProblemDialog, Seen, StateChip, kindLabel, stateLabel, type Deciding } from './problems';

/**
 * One problem, with all that was seen of it: what it is about, what was said
 * when it was seen last - every diagnostic of a build - and where and how
 * often it was seen, in one column; what became of it and the two answers in
 * another, apart, as a lambda's page has them.
 */
export function ProblemDetail({ access, id }: Readonly<{ access: Access; id: number }>) {
  const { token, deny, changed, overview } = access;

  const toast = useToast();

  const [problem, setProblem] = useState<AdminProblem | null>(null);
  const [failure, setFailure] = useState<string | null>(null);
  const [deciding, setDeciding] = useState<Deciding>(null);

  const load = useCallback(async () => {
    try {
      setProblem(await api.admin.problem(token, id));
      setFailure(null);
    } catch (error) {
      if (refusedToken(error)) {
        deny();
      } else {
        setFailure(error instanceof ApiError && error.status === 404 ? 'There is no such problem. Resolved problems are kept for 30 days.' : 'Could not load the problem.');
      }
    }
  }, [token, deny, id]);

  useEffect(() => {
    load();
  }, [load]);

  const back = (
    <Link to="/admin/problems" className="inline-flex items-center gap-1 text-[13px] text-accent-600 hover:underline dark:text-accent-400">
      <IconChevronLeft className="h-3.5 w-3.5" />
      Problems
    </Link>
  );

  if (!problem) {
    return (
      <div className="px-4 pb-16 pt-6 md:px-0">
        {back}
        <h1 className="mt-3 text-lg font-semibold">Problem #{id}</h1>
        <div className="mt-5">
          <Reading what="the problem" failure={failure} />
        </div>
      </div>
    );
  }

  const { details, trail, lambda } = problem;

  return (
    <div className="min-w-0 px-4 pb-16 pt-6 md:px-0">
      {back}

      <header className="mt-3">
        <div className="flex flex-wrap items-center gap-x-3 gap-y-2">
          <h1 className="text-lg font-semibold tracking-tight">{kindLabel(problem.kind)} <span className="font-normal text-slate-500">#{problem.id}</span></h1>
          <StateChip state={problem.state} />
        </div>
        <p className="mt-2 break-words text-sm text-ink-900 dark:text-slate-100">{problem.summary}</p>
        {overview?.assistant && problem.state !== 'resolved' && (
          <Link to={askAboutProblem(problem.id)} className="mt-2 inline-flex items-center gap-1 text-[13px] text-accent-600 hover:underline dark:text-accent-400">
            <IconSpark className="h-3.5 w-3.5" />
            Investigate with the assistant
          </Link>
        )}
      </header>

      <div className="mt-6 grid gap-6 lg:grid-cols-[minmax(0,1fr)_19rem]">
        <div className="min-w-0 space-y-6">
          <Card title="Seen">
            <Facts>
              {lambda && (
                <Fact label="Lambda">
                  {lambda.deleted ? (
                    <span className="font-mono">{lambda.publicKey} <span className="font-sans text-slate-500">(deleted)</span></span>
                  ) : (
                    <Link to={lambdaPage(lambda.publicKey)} className="font-mono text-accent-600 hover:underline dark:text-accent-400">{lambda.publicKey}</Link>
                  )}
                  {lambda.version != null && <span className="text-slate-500"> · version {lambda.version}</span>}
                </Fact>
              )}
              <Fact label="How often"><Seen problem={problem} /></Fact>
              <Fact label="First seen"><Ago at={problem.firstSeen} /></Fact>
              <Fact label="Last seen"><Ago at={problem.lastSeen} /></Fact>
              <Fact label={trail.nodes.length === 1 ? 'Server' : 'Servers'}>
                <span className="break-words font-mono text-[13px]">{trail.nodes.join(', ')}</span>
              </Fact>
              <Fact label={trail.releases.length === 1 ? 'Release' : 'Releases'}>{trail.releases.join(', ')}</Fact>
            </Facts>
          </Card>

          {details && (details.message || details.diagnostics.length > 0) && (
            <Card title={details.diagnostics.length > 0 ? 'What the build said' : 'What was said'} hint="As seen last.">
              {details.name && <p className="text-xs text-slate-500">{details.name}</p>}
              {details.message && <p className="mt-0.5 whitespace-pre-line break-words font-mono text-[13px]">{details.message}</p>}
              {details.diagnostics.length > 0 && (
                <ul className="mt-1 divide-y divide-grey-300 dark:divide-ink-800">
                  {details.diagnostics.map((diagnostic) => <Diagnostic key={diagnosticKey(diagnostic)} diagnostic={diagnostic} />)}
                </ul>
              )}
              {details.omitted > 0 && <p className="mt-2 text-xs text-slate-500">And {count(details.omitted)} more not kept.</p>}
            </Card>
          )}
        </div>

        <div className="space-y-6">
          <Actions hint="Seen by operators only; the owner is not told.">
            <Action label="State" state={stateLabel(problem)} note={<StateNote problem={problem} />}>
              <Decisions problem={problem} onDecide={setDeciding} className={actionButton} />
            </Action>
            {trail.dismissedNote && <Action label="Note when dismissed" state={<span className="whitespace-normal break-words">“{trail.dismissedNote}”</span>} />}
            {trail.resolvedNote && <Action label="Note when resolved" state={<span className="whitespace-normal break-words">“{trail.resolvedNote}”</span>} />}
          </Actions>
        </div>
      </div>

      <ProblemDialog
        token={token}
        deciding={deciding}
        onClose={() => setDeciding(null)}
        onDecided={(decided, dismissed) => {
          toast(dismissed ? 'Dismissed the problem.' : 'Resolved the problem.', 'success');
          setDeciding(null);
          setProblem({ ...decided, details: decided.details ?? problem.details });
          changed();
        }}
        deny={deny}
        failed={(message) => toast(message, 'error')}
      />
    </div>
  );
}

/** What becomes of a problem in the state it is in, and since when. */
function StateNote({ problem }: Readonly<{ problem: AdminProblem }>) {
  const { trail } = problem;

  switch (problem.state) {
    case 'resolved':
      return <>Resolved {trail.resolved && <Ago at={trail.resolved} />}. Kept as it was; should it happen again, a new problem opens. Removed 30 days after it was resolved.</>;
    case 'dismissed':
      return <>Dismissed {trail.dismissed && <Ago at={trail.dismissed} />}. Quiet while it recurs; resolves itself once its cause is gone.</>;
    default:
      return <>Counted on the dashboard until it is dismissed, resolved, or its cause is gone.</>;
  }
}

/** Where in the code a build said something: the file, its line and column as far as known. */
function whereOf(diagnostic: ProblemDiagnostic) {
  if (!diagnostic.file) {
    return null;
  }

  if (diagnostic.line <= 0) {
    return diagnostic.file;
  }

  return diagnostic.column > 0 ? `${diagnostic.file}:${diagnostic.line}:${diagnostic.column}` : `${diagnostic.file}:${diagnostic.line}`;
}

/**
 * A diagnostic by what it says and where: the compiler says the same thing at
 * the same place once, and the list is never reordered while it is shown.
 */
const diagnosticKey = (diagnostic: ProblemDiagnostic) => `${diagnostic.id}|${whereOf(diagnostic) ?? ''}|${diagnostic.message}`;

/** One thing a build said: how bad, its id and where, then the message. */
function Diagnostic({ diagnostic }: Readonly<{ diagnostic: ProblemDiagnostic }>) {
  const error = diagnostic.severity.toLowerCase() === 'error';
  const where = whereOf(diagnostic);

  return (
    <li className="py-2 text-[13px]">
      <p className="flex flex-wrap items-center gap-x-2 gap-y-0.5 font-mono text-xs">
        <span className={error ? 'text-red-600 dark:text-red-400' : 'text-amber-700 dark:text-amber-300'}>{diagnostic.id}</span>
        {where && <span className="break-all text-slate-500">{where}</span>}
      </p>
      <p className="mt-0.5 whitespace-pre-line break-words">{diagnostic.message}</p>
    </li>
  );
}
