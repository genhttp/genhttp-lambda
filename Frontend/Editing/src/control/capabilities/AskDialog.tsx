import { useEffect, useState, type FormEvent } from 'react';

import { ApiError, api, type LambdaCapability } from '@genhttp-lambda/kit/api';
import { Dialog } from '@genhttp-lambda/kit/components/Dialog';
import { IconSpinner } from '@genhttp-lambda/kit/components/Icons';
import { useToast } from '@genhttp-lambda/kit/components/Toast';
import { useEditorT } from '../../i18n';
import { useControl } from '../context';
import { CapabilityIcon, useCapabilityWords } from './words';

/**
 * Asking the site operator for a capability, saying what for - the section's
 * rows, the overview's tile and the dialog of a deployment that was refused
 * open it alike. A request that waits is changed the same way: what it says
 * is replaced.
 *
 * The simple view says it plainly, and the hint the capability gives is the
 * example in the box either way: what the operator wants to know to decide.
 */
export function AskDialog({ capability, open, onClose, onAsked }: {
  capability: LambdaCapability | null;
  open: boolean;
  onClose: () => void;
  onAsked?: (standing: LambdaCapability) => void;
}) {
  const control = useControl();
  const t = useEditorT();
  const simple = control.simple;
  const said = t.capabilities;
  const wordsOf = useCapabilityWords();
  const toast = useToast();

  const [purpose, setPurpose] = useState('');
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    if (open) {
      setPurpose(capability?.state === 'Pending' ? capability.purpose ?? '' : '');
    }
  }, [open, capability]);

  if (!capability) {
    return null;
  }

  const words = wordsOf(capability, simple);

  async function send(event: FormEvent) {
    event.preventDefault();

    if (!capability) {
      return;
    }

    setBusy(true);

    try {
      const standing = await api.requestCapability(control.privateKey, capability.id, purpose.trim());

      await control.refresh();
      onAsked?.(standing);
      onClose();
      toast(simple ? said.simple.asked : said.asked, 'success');
    } catch (error) {
      toast(error instanceof ApiError ? error.message : simple ? said.simple.failed : said.askFailed, 'error');
    } finally {
      setBusy(false);
    }
  }

  const id = `ask-${capability.id}`;

  return (
    <Dialog
      title={simple ? said.simple.dialog : said.askTitle(words.name)}
      open={open}
      onClose={onClose}
      footer={
        <>
          <button type="button" onClick={onClose} className="btn-ghost">{simple ? said.simple.cancel : said.cancel}</button>
          <button type="submit" form={id} disabled={busy || purpose.trim() === ''} className="btn-primary">
            {busy && <IconSpinner />}
            {simple ? said.simple.send : capability.state === 'Pending' ? said.save : said.send}
          </button>
        </>
      }
    >
      <form id={id} onSubmit={send}>
        {/* what is asked for, as the list says it: a name inside a sentence reads
            badly where the name is a phrase of its own, as in the simple view */}
        {simple && (
          <div className="mb-4 flex items-start gap-3">
            <span className="flex h-8 w-8 shrink-0 items-center justify-center rounded-full bg-slate-400/10 text-slate-600 dark:text-slate-300">
              <CapabilityIcon id={capability.id} className="h-4 w-4" />
            </span>
            <div className="min-w-0">
              <p className="text-sm font-medium">{words.name}</p>
              <p className="mt-0.5 text-[13px] text-slate-500">{words.summary}</p>
            </div>
          </div>
        )}
        {capability.state === 'Denied' && capability.note && (
          <p className="mb-4 whitespace-pre-line break-words border-l-2 border-slate-200 pl-3 text-[13px] text-slate-600 dark:border-ink-700 dark:text-slate-400">
            <span className="block text-xs text-slate-500">{simple ? said.simple.theySaid : said.operatorSaid}</span>
            {capability.note}
          </p>
        )}
        <label htmlFor={`${id}-purpose`} className="block text-sm font-medium">{simple ? said.simple.purpose : said.purpose}</label>
        <p className="mt-0.5 text-[13px] text-slate-500">{simple ? said.simple.purposeHint : said.purposeHint}</p>
        <textarea
          id={`${id}-purpose`}
          value={purpose}
          onChange={(event) => setPurpose(event.target.value)}
          maxLength={1000}
          rows={3}
          placeholder={words.hint ?? undefined}
          className="field mt-2 w-full text-sm"
        />
      </form>
    </Dialog>
  );
}
