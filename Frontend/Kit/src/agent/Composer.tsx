import type { ReactNode, RefObject } from 'react';

import { IconAlert, IconArrowUp, IconPaperclip, IconSpinner, IconStop } from '../components/Icons';
import type { Attachments } from '../components/useAttachments';
import { useT } from '../i18n';
import type { KitMessages } from '../locales/en';
import { bytes } from '../ui/format';
import { AttachedFiles } from './AttachedFiles';
import { usePromptComposer } from './usePromptComposer';

/** What the box says of itself: its buttons, and the files a message goes with. */
export type ComposerWords = Pick<KitMessages['workspace'], 'send' | 'stop' | 'stopping' | 'files'>;

/**
 * The box the agent is asked in - on /build, for a new app and at the foot of
 * the conversation about one, and in the editor's Change section. One box, so
 * that asking for an app and asking for a change of it are the same thing to
 * do wherever it is done.
 *
 * What is typed spans the box; under it, inside the frame, a bar with what
 * the message goes with - the paper clip where the agent takes files and the
 * page's own switches - and, at its end, how many are left and the button
 * that sends. While the agent works the button stops it instead, and the box
 * stays: the next message can be written while the last one is worked on.
 *
 * Enter sends and Shift + Enter starts a new line, as in every chat people
 * know; on a phone, whose keyboard has no Shift worth the name, Enter is a new
 * line and the button sends. It grows with what is typed, up to a point - all
 * of which, and taking files pasted, dropped or picked, is what every box
 * for the agent does (usePromptComposer).
 *
 * The frame is the page's: a lifted object on the sites (`.studio-object`,
 * which the /build composer is one of), a square surface in the editor and the
 * panel, whose panes are all square.
 */
export function Composer({
  value,
  onChange,
  onSend,
  onStop,
  placeholder,
  ready,
  busy = false,
  running = false,
  stopping = false,
  disabled = false,
  large = false,
  frame = 'object',
  field,
  id,
  controls,
  aside,
  send,
  footer,
  label,
  attachments,
  words,
  longest,
}: {
  value: string;
  onChange: (text: string) => void;
  onSend: () => void;
  /** Stops what the agent is doing; offered in place of sending while it works. */
  onStop?: () => void;
  placeholder: string;
  /** Whether what is in the box can be sent. */
  ready: boolean;
  /** Sending: the box keeps what it has until it was taken. */
  busy?: boolean;
  /** The agent is working on the last message. */
  running?: boolean;
  stopping?: boolean;
  disabled?: boolean;
  /** The first box of a page, before anything was said: taller, with larger words. */
  large?: boolean;
  /** How the box is drawn: a lifted object on the sites, a square surface in the editor. */
  frame?: 'object' | 'surface';
  field?: RefObject<HTMLTextAreaElement>;
  /** The box's id, for a label of the page's own to name it. */
  id?: string;
  /** What goes in the bar beside the paper clip: the page's own switches. */
  controls?: ReactNode;
  /** What goes before the button: how many are left today. */
  aside?: ReactNode;
  /** What the button says; Send unless the page says it otherwise. */
  send?: ReactNode;
  /** What goes under the box: a note on what is chosen. */
  footer?: ReactNode;
  /** What the box is, for whoever cannot see the placeholder. */
  label: string;
  /** The files the message goes with, where the agent takes any. */
  attachments?: Attachments | null;
  /** What it says, for a page that is not in the visitor's language: the panel is in English. */
  words?: ComposerWords;
  /** The longest message it takes, in characters; what the platform's agent is asked with unless the page says. */
  longest?: number;
}) {
  const visitors = useT().workspace;
  const said = words ?? visitors;

  const composer = usePromptComposer({
    value,
    attachments,
    onSend: () => {
      if (ready && !running) {
        onSend();
      }
    },
    disabled,
    tallest: large ? 320 : 280,
    longest,
    field,
  });

  const { policy, full, dragging } = composer;

  const look = frame === 'object'
    ? 'studio-object rounded-xl bg-white dark:bg-ink-900'
    : 'surface';

  return (
    <div>
      <div
        {...composer.drop}
        className={`${look} overflow-hidden transition-colors focus-within:border-accent-500 dark:focus-within:border-accent-400 ${
          disabled ? 'opacity-60' : ''
        } ${dragging ? '!border-accent-500 dark:!border-accent-400' : ''}`}
      >
        <AttachedFiles attachments={attachments} words={said.files} className={large ? 'px-4 pt-4' : 'px-3 pt-3'} />

        <textarea
          {...composer.textarea}
          id={id}
          value={value}
          onChange={(event) => onChange(event.target.value)}
          rows={2}
          disabled={disabled}
          aria-label={id ? undefined : label}
          placeholder={placeholder}
          className={`block w-full resize-none bg-transparent outline-none placeholder:text-grey-500 focus-visible:outline-none disabled:cursor-not-allowed ${
            large ? 'min-h-[6rem] px-5 py-4 text-lg leading-relaxed' : 'min-h-[4.75rem] px-4 py-3 text-[15px] leading-relaxed'
          }`}
        />

        {/* what the message goes with, and the button that sends it - under
            the words, so nothing beside them pushes them in */}
        <div className="flex flex-wrap items-center gap-x-4 gap-y-2 border-t border-grey-200 px-3 py-2 text-[13px] text-grey-700 dark:border-ink-800 dark:text-grey-400">
          {policy && (
            <>
              {composer.picker}
              <button
                type="button"
                onClick={composer.pick}
                disabled={disabled || full}
                title={said.files.attachHint(policy.maxCount, bytes(policy.maxBytes))}
                className="flex items-center gap-1.5 hover:text-grey-900 disabled:opacity-40 dark:hover:text-grey-100"
              >
                <IconPaperclip className="h-4 w-4" />
                {said.files.attach}
              </button>
            </>
          )}

          {controls}

          <span className="ml-auto flex items-center gap-3">
            {aside}

            {running && onStop ? (
              <button
                type="button"
                onClick={onStop}
                disabled={stopping}
                title={stopping ? said.stopping : said.stop}
                className="flex h-8 shrink-0 items-center justify-center gap-1.5 rounded-lg bg-grey-800 px-3 text-[13px] font-medium text-white transition hover:bg-grey-900 disabled:opacity-50 dark:bg-grey-200 dark:text-ink-950 dark:hover:bg-white"
              >
                {stopping ? <IconSpinner className="h-3.5 w-3.5" /> : <IconStop className="h-3 w-3" />}
                {stopping ? said.stopping : said.stop}
              </button>
            ) : (
              <button
                type="button"
                onClick={onSend}
                disabled={!ready || running || disabled}
                className="btn-send h-8 shrink-0 gap-1.5 px-3.5 text-[13px] font-semibold"
              >
                {send ?? said.send}
                {busy ? <IconSpinner className="h-3.5 w-3.5" /> : <IconArrowUp className="h-3.5 w-3.5" />}
              </button>
            )}
          </span>
        </div>
      </div>

      {attachments?.problem && (
        <p className="mt-2 flex items-start gap-1.5 px-1 text-xs text-amber-700 dark:text-amber-400">
          <IconAlert className="mt-px h-3.5 w-3.5 shrink-0" />
          {attachments.problem}
        </p>
      )}

      {footer && <div className="mt-2 flex flex-wrap items-center gap-x-4 gap-y-2 px-1 text-xs text-grey-700 dark:text-grey-400">{footer}</div>}
    </div>
  );
}
