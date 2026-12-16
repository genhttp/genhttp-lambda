import { isActive, type ChangeJob } from '@genhttp-lambda/kit/api';
import { FileList, RunFiles, RunHeader, RunProgress } from '@genhttp-lambda/kit/components/AgentRun';
import { useChoiceLabel, type AgentChoiceState } from '@genhttp-lambda/kit/components/AgentChoice';
import { useT } from '@genhttp-lambda/kit/i18n';
import { span } from '@genhttp-lambda/kit/ui/format';
import { useShared } from '@genhttp-lambda/kit/ui/words';
import { useProgressWords } from '@genhttp-lambda/kit/workspace/Turns';
import { useEditorT } from '../../i18n';
import type { Control } from '../context';
import { Outcome } from './Outcome';
import { StepText, Timeline } from './Steps';

/** One change: what was asked, where it has got to or how it ended, and everything the agent did on the way. */
export function JobCard({ control, job, choice, onAgain }: { control: Control; job: ChangeJob; choice: AgentChoiceState; onAgain: () => void }) {
  const said = useEditorT().change;
  const kit = useT();
  const shared = useShared();
  const ranOn = useChoiceLabel();
  const running = isActive(job);
  const offer = control.agent.state?.offer;
  const ran = ranOn(offer, job.options ?? { ...(job.model ? { model: job.model } : {}), ...(job.effort ? { effort: job.effort } : {}) });
  const given = job.feature ? control.features.find((f) => f.key === job.feature) : undefined;

  const metaParts = [
    given ? said.inFeature(given.name) : null,
    // only while the run is under way: once finished, Outcome says what happened
    // (and a plain question or merged draft was not "saved as a draft to review")
    running ? (job.deploy ? said.goesOnline : said.review) : null,
    ran || null,
    !running && job.seconds > 0 ? said.took(span(job.seconds, shared)) : null,
  ].filter((part): part is string => Boolean(part));

  // stopping it is the box's, under the card: the button that sent it stops it
  return (
    <article className="surface" aria-busy={running}>
      <RunHeader
        label={said.asked}
        prompt={job.prompt}
        meta={metaParts.length > 0 ? metaParts.join(' · ') : undefined}
      />

      {(job.attachments?.length ?? 0) > 0 && (
        <div className="border-b border-slate-200 px-4 py-2.5 dark:border-ink-800">
          <FileList files={job.attachments ?? []} download={kit.workspace.files.save} />
        </div>
      )}

      {running ? <Progress control={control} job={job} /> : <Outcome control={control} job={job} choice={choice} onAgain={onAgain} />}

      <RunFiles files={job.files ?? []} label={kit.workspace.files.forYou} download={kit.workspace.files.save} />

      {job.steps.some((step) => !control.simple || step.kind === 'say') && <Timeline job={job} running={running} simple={control.simple} />}

    </article>
  );
}

/** Where a running change has got to: in the queue, or at work, and for how long. */
function Progress({ control, job }: { control: Control; job: ChangeJob }) {
  const said = useEditorT().change;

  // the step it is on, when it is on one; what it said last is already on
  // the screen, underneath
  const pending = [...job.steps].reverse().find((step) => step.kind !== 'say');
  const doing = pending && !pending.done && !control.simple ? <StepText step={pending} said={said} /> : said.working;
  const waits = useProgressWords();

  return <RunProgress run={job} received={control.agent.received} doing={doing} words={{ ...waits, queued: said.queued, starting: said.starting, leaveOpen: said.leaveOpen }} />;
}
