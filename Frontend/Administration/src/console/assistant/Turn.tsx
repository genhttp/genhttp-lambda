import type { AgentStep, AssistantRun, RunFile } from '@genhttp-lambda/kit/api';
import { FileList, RunFiles, RunLog, RunOutcome, RunProgress, type ProgressWords, type Tone } from '@genhttp-lambda/kit/components/AgentRun';
import { workspace } from '@genhttp-lambda/kit/locales/en/workspace';
import { Reply } from '@genhttp-lambda/kit/workspace/Reply';
import { count, plural } from '../parts';
import { Changes } from './Changes';
import { StepText, doing } from './steps';

const PROGRESS: ProgressWords = {
  queued: (ahead) => `Waiting for ${plural(ahead, 'other run')}`,
  starting: 'Starting',
  leaveOpen: 'You can leave this page. The assistant keeps working, and the conversation is here when you come back.',
  waits: workspace.waits,
  until: (at) => workspace.until(at.toLocaleTimeString('en-US', { hour: '2-digit', minute: '2-digit' })),
};

/** How a run that did not finish is said, and what to do about it. */
const ENDED: Record<string, { tone: Tone; headline: string; note?: string }> = {
  timeout: { tone: 'warn', headline: 'Stopped at the time limit', note: 'Continue where it stopped, or raise the limit under Build agent.' },
  turns: { tone: 'warn', headline: 'Stopped at the step limit', note: 'Continue where it stopped, or raise the limit under Build agent.' },
  cancelled: { tone: 'quiet', headline: 'Stopped' },
  lost: { tone: 'bad', headline: 'The run was lost', note: 'The agent service restarted while it was at work.' },
  unauthorised: { tone: 'bad', headline: 'The agent service rejected its credentials', note: 'Check the account the agent runs on.' },
  failed: { tone: 'bad', headline: 'The run failed' },
};

/**
 * One message and what came of it: the operator's words to the right, and
 * underneath how far the assistant is, or how it ended - what it said, what
 * it changed of which lambda, the files it made, and every step it took.
 */
export function Turn({ run, received, newest, onAgain, onFile }: Readonly<{
  run: AssistantRun;
  received: number;
  /** Whether it is the last message, which alone can be tried again or answered. */
  newest: boolean;
  /** Tries again what stopped; left out while that is not possible. */
  onAgain?: () => void;
  onFile: (file: RunFile) => void;
}>) {
  const active = run.state === 'queued' || run.state === 'running';
  const calls = run.earlier + run.steps.filter((step) => step.kind !== 'say').length;

  return (
    <li className="space-y-3">
      <div className="flex flex-col items-end gap-2">
        <p className="sr-only">You</p>
        <div className="max-w-[85%] whitespace-pre-line break-words bg-grey-200/60 px-4 py-2.5 text-[15px] leading-relaxed text-grey-900 dark:bg-ink-850 dark:text-grey-100">
          {run.prompt}
        </div>
        {run.attachments && run.attachments.length > 0 && (
          <FileList files={run.attachments} download="Save" className="max-w-[85%] justify-end" onOpen={onFile} />
        )}
      </div>

      <article aria-label="Assistant" aria-busy={active} className="surface overflow-hidden">
        {active ? (
          <RunProgress
            run={{ state: run.state, waiting: run.wait?.position ?? 0, seconds: run.seconds, limit: run.timeLimit, wait: run.wait }}
            received={received}
            doing={doing(run.steps)}
            words={PROGRESS}
          />
        ) : (
          <Ended run={run} newest={newest} onAgain={onAgain} />
        )}

        <Changes changes={run.changes} />

        <RunFiles files={run.files ?? []} label="Files for you" download="Save" onOpen={onFile} />

        {run.steps.length > 0 && (
          <>
            {run.earlier > 0 && <p className="border-t border-slate-200 px-4 pt-2.5 text-xs text-slate-500 dark:border-ink-800">{count(run.earlier)} earlier steps are not listed.</p>}
            <RunLog steps={run.steps} running={active} label="Steps" count={calls} describe={described} />
          </>
        )}
      </article>
    </li>
  );
}

const described = (step: AgentStep) => <StepText step={step} />;

/** What stands above an answer: nothing, where the answer says it all. */
function headlineOf(run: AssistantRun): string | null {
  if (run.asked) {
    return 'The assistant needs an answer';
  }

  return run.reply ? null : 'Done';
}

function Ended({ run, newest, onAgain }: Readonly<{ run: AssistantRun; newest: boolean; onAgain?: () => void }>) {
  const reply = run.reply ? <Reply text={run.reply} /> : null;

  if (run.state === 'done') {
    return (
      <RunOutcome
        tone="answer"
        icon={false}
        headline={headlineOf(run)}
        summary={reply}
      />
    );
  }

  const ended = ENDED[run.reason ?? 'failed'] ?? ENDED.failed;

  return (
    <RunOutcome tone={ended.tone} headline={ended.headline} notes={ended.note && newest ? [ended.note] : []} summary={reply} detail={run.reason === 'cancelled' ? null : run.detail} detailLabel="Details">
      {newest && onAgain && (
        <button type="button" className="btn-secondary !px-3 !py-1.5 text-[13px]" onClick={onAgain}>
          {run.reason === 'timeout' || run.reason === 'turns' ? 'Continue' : 'Try again'}
        </button>
      )}
    </RunOutcome>
  );
}
