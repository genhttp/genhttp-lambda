import { useEffect, useState, type ReactNode } from 'react';

import { ApiError, api, refusedToken, type AdminLambdaDetail, type CapabilityState, type CapabilityStatus } from '@genhttp-lambda/kit/api';
import { Dialog } from '@genhttp-lambda/kit/components/Dialog';
import { IconDatabase, IconFolder, IconGlobe, IconKey, IconLayers, IconSpark, IconSpinner } from '@genhttp-lambda/kit/components/Icons';
import { bytes } from './parts';

/*
 * What the panel says about capabilities wherever it names them: on the
 * matrix of what the tiers allow, in the queue of requests and on a lambda's
 * page. In English, like the rest of the panel - an installation's own
 * capabilities in the words its host gave them.
 */

const MB = 1024 * 1024;

/** How a capability is drawn: as the editor draws the platform's own, and any other alike. */
export function CapabilityIcon({ id, className = 'h-4 w-4' }: { id: string; className?: string }) {
  const Icon = { database: IconDatabase, workspace: IconFolder, secrets: IconKey, connectivity: IconGlobe, agent: IconSpark }[id] ?? IconLayers;

  return <Icon className={className} />;
}

/** Where a lambda stands with a capability, in the operator's words. */
const STATES: Record<CapabilityState, { word: string; title: string; tone: string }> = {
  Active: { word: 'On', title: 'May use it, and has it', tone: 'bg-emerald-500/10 text-emerald-700 dark:text-emerald-400' },
  Available: { word: 'Allowed, off', title: 'May use it; its owner has not switched it on', tone: 'bg-slate-400/10 text-slate-600 dark:text-slate-300' },
  Requestable: { word: 'Not requested', title: 'Its tier lets the owner ask for it', tone: 'bg-slate-400/10 text-slate-500' },
  Pending: { word: 'Requested', title: 'Waiting for your decision', tone: 'bg-amber-500/15 text-amber-700 dark:text-amber-400' },
  Denied: { word: 'Declined', title: 'Declined or revoked by you, or denied by its tier', tone: 'bg-red-500/10 text-red-600 dark:text-red-400' },
  Unavailable: { word: 'Not offered', title: 'Its tier neither allows it nor lets the owner ask', tone: 'bg-slate-400/10 text-slate-400' },
};

export function StateChip({ state }: { state: CapabilityState }) {
  const shown = STATES[state] ?? STATES.Unavailable;

  return <Chip tone={shown.tone} title={shown.title}>{shown.word}</Chip>;
}

export function Chip({ tone, title, children }: { tone: string; title?: string; children: ReactNode }) {
  return (
    <span title={title} className={`inline-flex items-center whitespace-nowrap rounded-full px-2 py-0.5 text-[11px] font-medium ${tone}`}>
      {children}
    </span>
  );
}

/** That the code online, or the newest, uses a capability, as far as what is written tells. */
export function UsedChip() {
  return <Chip tone="bg-slate-400/10 text-slate-600 dark:text-slate-300" title="The online or latest version uses it">used by code</Chip>;
}

/** A capability as a decision needs it, wherever it is made. */
export interface Decided {
  publicKey: string;
  id: string;
  name: string;
  stateful: boolean;
  status?: CapabilityStatus | null;
  /** Whether the lambda may use it now. */
  granted: boolean;
  purpose?: string | null;
  uses: boolean;
  /** What the lambda's code chooses of what it reaches through it, whatever its request says. */
  chooses?: string | null;
}

/**
 * The operator's decision on one lambda's capability, with a note for its
 * owner: allowing - with the room its data may take, for one that keeps
 * data - or declining, which takes back what was allowed as well, the
 * tier's rule included. Never deletes: what the lambda keeps stays until
 * its owner switches the capability off.
 */
export function DecisionDialog({ token, target, allow, room, onClose, onDecided, deny, failed }: {
  token: string;
  /** What is being decided, or nothing while the dialog is closed. */
  target: Decided | null;
  allow: boolean | null;
  /** The room the lambda's data has now, and whether that is its own rather than its tier's. */
  room?: { bytes: number; own: boolean } | null;
  onClose: () => void;
  onDecided: (detail: AdminLambdaDetail, allow: boolean) => void;
  deny: () => void;
  failed: (message: string) => void;
}) {
  const [note, setNote] = useState('');
  const [allowance, setAllowance] = useState('');
  const [busy, setBusy] = useState(false);

  const open = target !== null && allow !== null;

  useEffect(() => {
    if (open) {
      setNote('');
      setAllowance('');
    }
  }, [open, target?.publicKey, target?.id]);

  const megabytes = allowance.trim() === '' ? null : Number(allowance.trim());
  const valid = megabytes === null || (Number.isFinite(megabytes) && megabytes > 0);

  async function decide() {
    if (!target || allow === null || !valid) {
      return;
    }

    setBusy(true);

    try {
      const dataBytes = allow && target.stateful && megabytes !== null ? Math.round(megabytes * MB) : null;
      onDecided(await api.admin.decideCapability(token, target.publicKey, target.id, { allow, note, dataBytes }), allow);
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

  const revoking = !allow && target?.granted;
  const name = target?.name ?? '';
  const key = target?.publicKey ?? '';

  return (
    <Dialog
      title={allow ? `Allow ${name} for “${key}”?` : revoking ? `Revoke ${name} for “${key}”?` : `Decline ${name} for “${key}”?`}
      open={open}
      onClose={onClose}
      footer={
        <>
          <button type="button" onClick={onClose} className="btn-ghost">Cancel</button>
          <button type="button" onClick={decide} disabled={busy || !valid} className={allow ? 'btn-primary' : 'btn-danger'}>
            {busy && <IconSpinner />}
            {allow ? 'Allow' : revoking ? 'Revoke' : 'Decline'}
          </button>
        </>
      }
    >
      {target?.purpose && (
        <div className="mb-4">
          <p className="text-[13px] font-medium">Requested purpose</p>
          <blockquote className="mt-1 whitespace-pre-line break-words border-l-2 border-slate-300 pl-3 text-sm text-slate-700 dark:border-ink-700 dark:text-slate-300">
            {target.purpose}
          </blockquote>
        </div>
      )}

      <p className="text-sm text-slate-600 dark:text-slate-400">
        {allow
          ? target?.chooses
            ? `Takes effect on the next request. Whatever the request says, the lambda’s code then chooses ${target.chooses}. Draft previews rebuild automatically.`
            : 'Takes effect on the next request. Draft previews rebuild automatically.'
          : target?.uses
            ? 'Takes effect on the next request. Because this lambda’s code uses it, the code stops compiling and running until it no longer does. Data it keeps is never deleted.'
            : 'Takes effect on the next request. Data it keeps is never deleted, and the owner can submit a new request.'}
      </p>

      {allow && target?.stateful && (
        <>
          <label className="mt-4 block text-[13px] font-medium" htmlFor="decision-room">
            Data allowance <span className="font-normal text-slate-500">(optional)</span>
          </label>
          <div className="mt-1 flex items-center gap-2">
            <input
              id="decision-room"
              inputMode="decimal"
              value={allowance}
              onChange={(event) => setAllowance(event.target.value)}
              placeholder={room ? String(Math.round((room.bytes / MB) * 100) / 100) : ''}
              className={`field w-32 text-sm ${valid ? '' : '!border-red-500'}`}
            />
            <span className="text-[13px] text-slate-500">MB</span>
          </div>
          <p className="mt-1 text-xs text-slate-500">
            Shared by the database and the workspace.{' '}
            {room ? <>Now {bytes(room.bytes)}{room.own ? ', set for this lambda' : ', its tier’s'}. </> : null}
            Leave empty to keep it.
          </p>
        </>
      )}

      <label className="mt-4 block text-[13px] font-medium" htmlFor="decision-note">
        Note <span className="font-normal text-slate-500">(optional, shown to owner)</span>
      </label>
      <textarea
        id="decision-note"
        value={note}
        onChange={(event) => setNote(event.target.value)}
        maxLength={500}
        rows={2}
        placeholder={allow ? 'Approved for the weather forecast' : 'Open proxy endpoints are not permitted'}
        className="field mt-1 w-full text-sm"
      />
    </Dialog>
  );
}
