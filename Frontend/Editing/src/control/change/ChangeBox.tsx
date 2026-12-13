import { useState, type RefObject } from 'react';

import { Composer } from '@genhttp-lambda/kit/agent/Composer';
import { useAllowanceReset } from '@genhttp-lambda/kit/agent/useAllowanceReset';
import { useRememberedOnline } from '@genhttp-lambda/kit/agent/useRememberedOnline';
import type { AgentState, ChangeJob } from '@genhttp-lambda/kit/api';
import { AgentChoice, type AgentChoiceState } from '@genhttp-lambda/kit/components/AgentChoice';
import { IconAlert, IconDraft } from '@genhttp-lambda/kit/components/Icons';
import { useAttachments } from '@genhttp-lambda/kit/components/useAttachments';
import { useLanguage, useT } from '@genhttp-lambda/kit/i18n';
import { Switch } from '@genhttp-lambda/kit/ui/ui';
import { useEditorT } from '../../i18n';
import type { Control } from '../context';

/**
 * The box a change is asked for in: what to change, in which draft, whether
 * it goes online once it works, and on what the agent makes it.
 *
 * The kit's box (agent/Composer), the one /build asks in, drawn square as
 * the editor's panes are: Enter sends, the paper clip, the switch and the
 * options are in the bar under the words, and while the agent works the
 * button stops it - so a change is asked for the same way an app is. Which
 * draft it goes into is the editor's own, above the box.
 */
export function ChangeBox({
  control,
  state,
  prompt,
  onPrompt,
  field,
  next,
  target,
  answering,
  choice,
  running,
  stopping,
  onStop,
}: {
  control: Control;
  state: AgentState;
  prompt: string;
  onPrompt: (text: string) => void;
  field: RefObject<HTMLTextAreaElement>;
  /** Whether this follows a change, which changes what the box asks. */
  next: boolean;
  /** The feature to go on with, as the page suggests it; a new one when null. */
  target: string | null;
  /** The change whose question the next message answers, where the last one asked. */
  answering: ChangeJob | null;
  choice: AgentChoiceState;
  /** Whether a change is under way, which the button stops rather than sending another. */
  running: boolean;
  stopping: boolean;
  /** Asks whether to stop the change under way; nothing where the agent cannot be stopped. */
  onStop?: () => void;
}) {
  const t = useEditorT();
  const kit = useT();
  const said = t.change;
  const plain = t.simple;
  const language = useLanguage();
  const attachments = useAttachments(state.offer.attachments, kit.workspace.files);
  const reset = useAllowanceReset();

  const [online, toggleOnline] = useRememberedOnline();
  const [picked, setWhere] = useState<string>(target ?? '');

  const { features } = control;

  // merged or deleted since it was picked: a new one, then
  const where = features.some((f) => f.key === picked) ? picked : '';
  const limit = control.summary?.limits.features ?? Infinity;
  const full = features.length >= limit;
  const [sending, setSending] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const spent = state.left <= 0;
  const wanted = prompt.trim();
  const room = where !== '' || !full;
  const ready = wanted.length >= 3 && !sending && !spent && room && choice.ready && !attachments.uploading;

  async function send() {
    if (!ready || running) {
      return;
    }

    setSending(true);
    setError(null);

    const refused = await control.agent.start({
      prompt: wanted,
      deploy: online,
      ...choice.request,
      language,
      feature: where || undefined,
      view: control.simple ? 'simple' : 'full',
      attachments: attachments.ids.length > 0 ? attachments.ids : undefined,
      continues: answering?.id,
    });

    setSending(false);

    if (refused) {
      setError(refused);
    } else {
      onPrompt('');
      attachments.clear();
    }
  }

  const problems = (control.summary?.recentProblems.length ?? 0) > 0;
  const ideas = problems ? [said.fixLog, ...said.ideas] : said.ideas;

  // what going online means is said where the switch is, rather than under every box
  const onlineMeans = control.simple ? (online ? plain.askOnline : plain.askDraft) : online ? said.goOnlineOn : said.goOnlineOff;

  return (
    <div>
      <div className="mb-2 flex flex-wrap items-center justify-between gap-x-4 gap-y-1.5">
        <label htmlFor="change-prompt" className="block text-[15px] font-medium">
          {answering ? said.answering : next ? said.placeholderNext : said.label}
        </label>

        {/* where it works: a draft of its own, or one to go on with - which
            is only a question once there is one to go on with */}
        {features.length > 0 && (
          <label className="flex items-center gap-2 text-[13px] text-slate-600 dark:text-slate-400" title={said.whereTitle}>
            <IconDraft className="h-3.5 w-3.5 shrink-0 text-slate-400" />
            {said.where}
            <select
              value={where}
              onChange={(event) => setWhere(event.target.value)}
              className="max-w-[14rem] truncate rounded border border-slate-200 bg-transparent px-1.5 py-0.5 text-[13px] dark:border-ink-800"
            >
              <option value="" disabled={full}>{said.newFeature}</option>
              {features.map((feature) => (
                <option key={feature.key} value={feature.key}>{feature.name}</option>
              ))}
            </select>
          </label>
        )}
      </div>

      <Composer
        id="change-prompt"
        frame="surface"
        value={prompt}
        onChange={onPrompt}
        onSend={() => void send()}
        onStop={onStop}
        placeholder={answering ? said.placeholderAnswer : said.placeholder}
        label={answering ? said.answering : said.label}
        ready={ready}
        busy={sending}
        running={running}
        stopping={stopping}
        field={field}
        attachments={attachments}
        send={said.send}
        controls={
          <>
            <span className="flex items-center gap-2" title={onlineMeans}>
              <Switch on={online} onToggle={toggleOnline} labelledBy="change-online" />
              <span id="change-online">{said.goOnline}</span>
            </span>

            <AgentChoice choice={choice} />
          </>
        }
        aside={<Allowance state={state} />}
        footer={choice.guarded ? said.unlimited : undefined}
      />

      {!room && (
        <p className="mt-3 text-sm text-amber-600 dark:text-amber-400">{said.full(limit)}</p>
      )}

      {spent && <p className="mt-3 text-sm text-amber-600 dark:text-amber-400">{said.noneLeft(reset)}</p>}

      {error && (
        <p className="mt-3 flex items-start gap-2 text-sm text-red-500">
          <IconAlert className="mt-0.5 h-4 w-4 shrink-0" /> {error}
        </p>
      )}

      {wanted === '' && !spent && !running && (
        <div className="mt-4 flex flex-wrap gap-1.5">
          {ideas.map((idea) => (
            <button
              key={idea}
              type="button"
              onClick={() => {
                onPrompt(idea);
                field.current?.focus();
              }}
              className="rounded-full border border-slate-200 px-3 py-1 text-[13px] text-slate-600 transition-colors hover:border-slate-300 hover:text-slate-900 dark:border-ink-800 dark:text-slate-400 dark:hover:border-ink-700 dark:hover:text-slate-200"
            >
              {idea}
            </button>
          ))}
        </div>
      )}
    </div>
  );
}

/** How many more the owner may ask for today, beside the button that spends one. */
function Allowance({ state }: { state: AgentState }) {
  const said = useEditorT().change;

  return (
    <span
      title={said.leftTitle}
      className={`text-xs tabular-nums ${state.left === 0 ? 'text-amber-600 dark:text-amber-400' : 'text-slate-500'}`}
    >
      {said.left(state.left, state.perDay)}
    </span>
  );
}
