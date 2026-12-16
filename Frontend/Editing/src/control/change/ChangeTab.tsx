import { useEffect, useRef, useState } from 'react';
import { useLocation, useNavigate, useSearchParams } from 'react-router-dom';

import { isActive } from '@genhttp-lambda/kit/api';
import { useAgentChoice } from '@genhttp-lambda/kit/components/AgentChoice';
import { Dialog } from '@genhttp-lambda/kit/components/Dialog';
import { IconAlert } from '@genhttp-lambda/kit/components/Icons';
import { Section } from '@genhttp-lambda/kit/ui/ui';
import { Loading } from '@genhttp-lambda/kit/ui/Loading';
import { useEditorT } from '../../i18n';
import { useControl } from '../context';
import { ChangeBox } from './ChangeBox';
import { JobCard } from './JobCard';
import { OwnAgent } from './OwnAgent';
import { useDraft } from './useDraft';

/**
 * Asking the agent of this installation for a change.
 *
 * Built like a conversation with somebody who does the work while you watch:
 * what you asked for at the top, what it is doing underneath as it does it,
 * and how it ended with what to do next - look at the difference, open it,
 * or put the version before back. Under it the box, as on /build: the next
 * thing can be written while the last is worked on, and the button stops
 * what is under way.
 *
 * The change itself is followed by the frame (control/agent.ts), so this only
 * draws it: leaving the section does not stop anything, and coming back finds
 * it where it got to.
 *
 * The agent works in a feature - a draft, to the owner: a new one, or one
 * the owner picks to go on with - so what it does is tried at the feature's
 * own address before any visitor sees it. Told to put it online, it merges
 * the feature into the next version once it works and deploys that; told
 * not to, it leaves the draft for the owner to try and put online from here.
 */
export function ChangeTab() {
  const control = useControl();
  const t = useEditorT();
  const said = t.change;
  const heading = t.frame.sections.change;

  const { agent } = control;
  const state = agent.state;
  const job = state?.job ?? null;
  const running = isActive(job);

  // what the box asks with, which going on from a change asks with as well
  const choice = useAgentChoice(state?.offer);

  const [prompt, setPrompt] = useDraft(control.lambda.publicKey);
  const composer = useRef<HTMLTextAreaElement>(null);

  // a feature asked for by the link - "ask the agent" on a feature - or the
  // one the last change left open, which is what a next request builds on
  const location = useLocation();
  const navigate = useNavigate();
  const [params, setParams] = useSearchParams();
  const open = (key?: string | null) => (key && control.features.some((f) => f.key === key) ? key : null);
  const target = open(params.get('feature')) ?? open(job?.result?.feature) ?? null;

  // a request the link suggests - bringing a draft up to date - goes into the
  // box once, to be sent or changed; a reload does not put it back
  const suggested = params.get('ask');
  const shouldFocus = (location.state as { focus?: boolean } | null)?.focus === true;

  useEffect(() => {
    if (!suggested) {
      return;
    }

    setPrompt(suggested);
    setParams((was) => {
      const next = new URLSearchParams(was);
      next.delete('ask');
      return next;
    }, { replace: true });

    window.requestAnimationFrame(() => composer.current?.focus());
  }, [suggested, setPrompt, setParams]);

  // "Request a change" from the overview lands straight in the box once the
  // agent state is loaded, clearing the router state so a reload does not steal focus
  useEffect(() => {
    if (!shouldFocus || !state?.available) {
      return;
    }

    navigate(`${location.pathname}${location.search}`, { replace: true, state: null });
    window.requestAnimationFrame(() => composer.current?.focus());
  }, [shouldFocus, state?.available, location.pathname, location.search, navigate]);

  /*
   * Stopping is asked first - a change stopped is lost - and the button says
   * it is stopping until the change says it has stopped: a container is
   * killed a moment after it is asked to be.
   */
  const [asking, setAsking] = useState(false);
  const [halting, setHalting] = useState(false);
  const [stopError, setStopError] = useState<string | null>(null);

  useEffect(() => {
    if (!running) {
      setHalting(false);
    }
  }, [running]);

  // looking at the section is looking at how the last change ended
  const { seen } = agent;

  useEffect(() => {
    seen();
  }, [seen, job?.state]);

  if (!state) {
    return (
      <Section title={heading} hint={said.hint}>
        {agent.failure ? (
          <p className="flex items-center gap-2 py-10 text-sm text-red-500">
            <IconAlert className="h-4 w-4" /> {agent.failure}
          </p>
        ) : (
          <Loading className="py-10">{said.reading}</Loading>
        )}
      </Section>
    );
  }

  if (!state.available) {
    return (
      <Section title={heading}>
        <div className="max-w-2xl">
          <OwnAgent control={control} alone />
        </div>
      </Section>
    );
  }

  /** Puts words into the box and the cursor at their end, to ask again or build on them. */
  const prefill = (text: string) => {
    setPrompt(text);

    window.requestAnimationFrame(() => {
      const field = composer.current;

      if (field) {
        field.focus();
        field.setSelectionRange(text.length, text.length);
        field.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
      }
    });
  };

  return (
    <Section title={heading} hint={said.hint}>
      <div className="max-w-4xl space-y-6">
        {job && <JobCard control={control} job={job} choice={choice} onAgain={() => prefill(job.prompt)} />}

        <ChangeBox
          key={target ?? 'new'}
          control={control}
          state={state}
          prompt={prompt}
          onPrompt={setPrompt}
          field={composer}
          next={job != null}
          target={target}
          answering={job?.result?.asked ? job : null}
          choice={choice}
          running={running}
          stopping={halting}
          onStop={state.offer.cancels === false ? undefined : () => setAsking(true)}
        />

        {stopError && <p className="-mt-3 text-sm text-red-500">{stopError}</p>}

        <OwnAgent control={control} />
      </div>

      <Dialog
        title={said.stopTitle}
        open={asking}
        onClose={() => setAsking(false)}
        footer={
          <>
            <button type="button" onClick={() => setAsking(false)} className="btn-ghost">
              {said.keepGoing}
            </button>
            <button
              type="button"
              className="btn-danger"
              onClick={async () => {
                setAsking(false);
                setHalting(true);

                const refused = await agent.stop();

                setStopError(refused);

                if (refused) {
                  setHalting(false);
                }
              }}
            >
              {said.stopIt}
            </button>
          </>
        }
      >
        <p className="text-slate-600 dark:text-slate-400">{said.stopText}</p>
      </Dialog>
    </Section>
  );
}
