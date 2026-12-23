import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';

import { Composer } from '@genhttp-lambda/kit/agent/Composer';
import { ApiError, api, isOver, type AssistantConversationListing, type AssistantOffer, type RunFile } from '@genhttp-lambda/kit/api';
import { IconChevronLeft, IconPlus } from '@genhttp-lambda/kit/components/Icons';
import { useToast } from '@genhttp-lambda/kit/components/Toast';
import { useAttachments } from '@genhttp-lambda/kit/components/useAttachments';
import { workspace } from '@genhttp-lambda/kit/locales/en/workspace';
import { Loading } from '@genhttp-lambda/kit/ui/Loading';
import { Ago, Section } from '@genhttp-lambda/kit/ui/ui';
import { STARTERS, startOf } from './assistant/asking';
import { turnedAway } from './assistant/refusal';
import { Turn } from './assistant/Turn';
import { useConversation } from './assistant/useConversation';
import type { Access } from './context';
import { Card, Reading, actionButton, plural } from './parts';

/** What the box says of itself. The workspace's words in English, since the panel is in English whatever the visitor's language. */
const BOX = { send: workspace.send, stop: workspace.stop, stopping: workspace.stopping, files: workspace.files };

const pageOf = (id: string) => `/admin/assistant/${id}`;

/**
 * The agent of the installation, working for its operator: a conversation, as
 * on /build, with an agent that has the tools of this panel and can work on
 * the code of any lambda.
 *
 * What it answers is prose; what it did is not taken from that. Every step
 * and every change under an answer is what the platform recorded as it
 * happened, with the lambda it happened to.
 *
 * What it runs on and how long it may take are the installation's, set under
 * Build agent - nothing to choose here (owner).
 */
export function AssistantSection({ access, id }: Readonly<{ access: Access; id?: string }>) {
  const { token, deny } = access;

  const [offer, setOffer] = useState<AssistantOffer | null>(null);
  const [failure, setFailure] = useState<string | null>(null);

  useEffect(() => {
    api.assistant.offer(token)
      .then(setOffer)
      .catch((error) => {
        if (turnedAway(error)) {
          deny();
        } else {
          setFailure(error instanceof ApiError && error.status === 404
            ? 'This installation has no assistant: no agent is configured, or the one that is cannot work for the operator.'
            : 'Could not load the assistant.');
        }
      });
  }, [token, deny]);

  return (
    <Section
      flush
      title="Assistant"
      hint="Works for you with the tools of this panel and can change the code of any lambda. It has no access to the internet and cannot read secret values."
      actions={offer && id ? (
        <Link to="/admin/assistant" className={`btn-secondary ${actionButton}`}>
          <IconPlus className="h-3.5 w-3.5" />
          New conversation
        </Link>
      ) : undefined}
    >
      {offer ? <Conversation key={id ?? 'new'} access={access} offer={offer} id={id} /> : <div className="px-4 md:px-0"><Reading what="the assistant" failure={failure} /></div>}
    </Section>
  );
}

function Conversation({ access, offer, id }: Readonly<{ access: Access; offer: AssistantOffer; id?: string }>) {
  const { token, deny, changed } = access;

  const toast = useToast();
  const navigate = useNavigate();
  const [params] = useSearchParams();

  const { conversation, received, gone, unreadable, take } = useConversation(token, id, deny);

  const [prompt, setPrompt] = useState(() => (id ? '' : startOf(params) ?? ''));
  const [sending, setSending] = useState(false);
  const [stopping, setStopping] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);

  const field = useRef<HTMLTextAreaElement>(null);
  const end = useRef<HTMLDivElement>(null);

  const fail = useCallback((error: unknown, fallback: string) => {
    if (turnedAway(error)) {
      deny();
    } else {
      setProblem(error instanceof ApiError && error.status > 0 ? error.message : fallback);
    }
  }, [deny]);

  /* ------------------------------------------------ files */

  // no link leads to one, since a link carries no token: fetched and handed to the browser
  const save = useCallback(async (file: RunFile) => {
    try {
      const url = URL.createObjectURL(await api.assistant.file(token, file.id));
      const link = document.createElement('a');

      link.href = url;
      link.download = file.name;
      link.click();

      window.setTimeout(() => URL.revokeObjectURL(url), 60_000);
    } catch (error) {
      if (turnedAway(error)) {
        deny();
      } else {
        toast(error instanceof ApiError && error.status === 404 ? `${file.name} is not kept any more.` : `Could not download ${file.name}.`, 'error');
      }
    }
  }, [token, deny, toast]);

  const store = useMemo(() => ({
    upload: (file: File, type: string) => api.assistant.upload(token, file, type),
    open: (file: RunFile) => void save(file),
  }), [token, save]);

  const attachments = useAttachments(offer.attachments, workspace.files, store);

  /* ------------------------------------------------ what is under way */

  const runs = conversation?.runs ?? [];
  const last = runs.at(-1);
  const running = last !== undefined && !isOver(last.state);
  const asked = last?.asked === true;
  const invitation = id ? 'Ask or tell the assistant something else…' : 'Ask about this installation, or say what should be done…';

  useEffect(() => {
    if (!running) {
      setStopping(false);
    }
  }, [running]);

  // what the assistant changed - a problem solved, a request decided - counts beside the sections
  const worked = useRef(false);

  useEffect(() => {
    if (worked.current && !running) {
      changed();
    }

    worked.current = running;
  }, [running, changed]);

  // the newest message is what a conversation is opened for, and what follows sending one
  useLayoutEffect(() => {
    if (runs.length > 0) {
      end.current?.scrollIntoView({ block: 'end' });
    }
  }, [runs.length]);

  // an answer that arrives while the end is in view keeps it in view
  useLayoutEffect(() => {
    const mark = end.current;

    if (mark && last && isOver(last.state) && mark.getBoundingClientRect().top < window.innerHeight + 200) {
      mark.scrollIntoView({ block: 'nearest' });
    }
  }, [last?.state]); // eslint-disable-line react-hooks/exhaustive-deps

  useEffect(() => {
    const box = field.current;

    if (box && !id) {
      box.focus({ preventScroll: true });
      box.setSelectionRange(box.value.length, box.value.length);
    }
  }, [id]);

  /* ------------------------------------------------ asking and stopping */

  async function ask(message?: string) {
    setSending(true);
    setProblem(null);

    try {
      const started = await api.assistant.ask(token, message === undefined ? {} : { prompt: message, attachments: attachments.ids }, id);

      if (message !== undefined) {
        setPrompt('');
        attachments.clear();
      }

      if (id) {
        take(started.run);
      } else {
        navigate(pageOf(started.conversation), { replace: params.size > 0 });
      }
    } catch (error) {
      fail(error, 'Could not reach the assistant. Please try again.');
    } finally {
      setSending(false);
    }
  }

  async function stop() {
    if (!id) return;

    setStopping(true);
    setProblem(null);

    try {
      take(await api.assistant.stop(token, id));
    } catch (error) {
      setStopping(false);
      fail(error, 'Could not stop the assistant. Please try again.');
    }
  }

  function start(text: string) {
    setPrompt(text);

    window.requestAnimationFrame(() => {
      field.current?.focus();
      field.current?.setSelectionRange(text.length, text.length);
    });
  }

  const ready = prompt.trim().length > 0 && !sending && !attachments.uploading;

  return (
    <div className="grid gap-6 px-4 md:px-0 lg:grid-cols-[minmax(0,1fr)_17rem]">
      <div className="flex min-w-0 flex-col">
        {id && (
          <Link to="/admin/assistant" className="mb-4 inline-flex items-center gap-1 self-start text-[13px] text-accent-600 hover:underline dark:text-accent-400 lg:hidden">
            <IconChevronLeft className="h-3.5 w-3.5" />
            All conversations
          </Link>
        )}

        {gone ? (
          <p className="text-sm text-slate-600 dark:text-slate-400">
            This conversation is not kept any more: messages are removed after 30 days. <Link to="/admin/assistant" className="link">Start a new one</Link>
          </p>
        ) : (
          <>
            {!id && <Start onPick={start} />}

            {id && !conversation && <Loading>{unreadable ? 'Could not load the conversation. Trying again…' : 'Loading the conversation…'}</Loading>}

            {runs.length > 0 && (
              <ol className="space-y-8">
                {runs.map((run, index) => (
                  <Turn
                    key={run.id}
                    run={run}
                    received={received}
                    newest={index === runs.length - 1}
                    onAgain={sending ? undefined : () => void ask()}
                    onFile={(file) => void save(file)}
                  />
                ))}
              </ol>
            )}

            {/* stays at the foot of the window while a long conversation is read */}
            <div className="sticky bottom-0 -mb-6 bg-grey-50 pb-6 pt-5 dark:bg-ink-950">
              {problem && <p role="alert" className="mb-2 text-sm text-red-600 dark:text-red-400">{problem}</p>}

              <Composer
                value={prompt}
                onChange={setPrompt}
                onSend={() => void ask(prompt.trim())}
                onStop={() => void stop()}
                placeholder={asked ? 'Type your answer…' : invitation}
                label="Message to the assistant"
                ready={ready}
                busy={sending}
                running={running}
                stopping={stopping}
                frame="surface"
                field={field}
                attachments={attachments}
                words={BOX}
                longest={offer.longestMessage}
              />
            </div>
            <div ref={end} aria-hidden="true" />
          </>
        )}
      </div>

      {/* beside a conversation where there is room; on a phone only where a new one starts */}
      <div className={id ? 'hidden lg:block' : ''}>
        <Recent access={access} current={id} state={last?.state} />
      </div>
    </div>
  );
}

/** Before anything was said: what it does, and what to begin with. */
function Start({ onPick }: Readonly<{ onPick: (prompt: string) => void }>) {
  return (
    <div>
      <h2 className="text-lg font-semibold tracking-tight">What needs doing?</h2>
      <p className="mt-1.5 max-w-prose text-sm text-slate-600 dark:text-slate-400">
        The assistant reads what this panel shows, changes what it can change, and works on the code of your lambdas. It asks before it deletes or blocks anything,
        and lists every step it takes.
      </p>

      <div className="mt-4 flex flex-wrap gap-2">
        {STARTERS.map((starter) => (
          <button key={starter.title} type="button" onClick={() => onPick(starter.prompt)} title={starter.prompt} className={`btn-secondary ${actionButton}`}>
            {starter.title}
          </button>
        ))}
      </div>
    </div>
  );
}

const STATES: Partial<Record<AssistantConversationListing['state'], string>> = {
  queued: 'Waiting',
  running: 'At work',
  failed: 'Did not finish',
  cancelled: 'Stopped',
};

/** The conversations the platform still keeps, whichever browser they were held in. */
function Recent({ access, current, state }: Readonly<{ access: Access; current?: string; state?: string }>) {
  const { token, deny } = access;

  const [listed, setListed] = useState<AssistantConversationListing[] | null>(null);
  const [failure, setFailure] = useState<string | null>(null);

  // read again where the open one changed how it stands
  useEffect(() => {
    let alive = true;

    api.assistant.list(token)
      .then((read) => {
        if (alive) {
          setListed(read);
          setFailure(null);
        }
      })
      .catch((error) => {
        if (!alive) return;

        if (turnedAway(error)) {
          deny();
        } else {
          setFailure('Could not load the conversations.');
        }
      });

    return () => {
      alive = false;
    };
  }, [token, deny, current, state]);

  if (listed?.length === 0) {
    return null;
  }

  return (
    <Card title="Conversations" hint="Kept for 30 days." flush>
      {listed === null ? (
        <div className="p-4"><Reading what="conversations" failure={failure} /></div>
      ) : (
        <ul className="max-h-[32rem] divide-y divide-grey-300 overflow-y-auto dark:divide-ink-800">
          {listed.map((item) => {
            const said = item.asked ? 'Needs an answer' : STATES[item.state];
            const urgent = item.asked || item.state === 'failed';

            return (
              <li key={item.id}>
                <Link
                  to={pageOf(item.id)}
                  aria-current={item.id === current ? 'page' : undefined}
                  className={`block px-4 py-2.5 text-[13px] hover:bg-slate-50 dark:hover:bg-ink-850 ${item.id === current ? 'bg-slate-100 dark:bg-ink-850' : ''}`}
                >
                  <span className="line-clamp-2 break-words font-medium text-ink-900 dark:text-slate-100">{item.title}</span>
                  <span className="mt-0.5 flex flex-wrap gap-x-2 text-xs text-slate-500">
                    <Ago at={item.updated} />
                    <span>{plural(item.messages, 'message')}</span>
                    {said && <span className={urgent ? 'text-amber-700 dark:text-amber-400' : ''}>{said}</span>}
                  </span>
                </Link>
              </li>
            );
          })}
        </ul>
      )}
    </Card>
  );
}
