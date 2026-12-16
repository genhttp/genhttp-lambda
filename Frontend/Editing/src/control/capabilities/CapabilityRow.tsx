import type { ReactNode } from 'react';

import type { LambdaCapability } from '@genhttp-lambda/kit/api';
import { Dialog } from '@genhttp-lambda/kit/components/Dialog';
import { IconAlert, IconChevronRight, IconCode, IconSpinner } from '@genhttp-lambda/kit/components/Icons';
import { bytes } from '@genhttp-lambda/kit/ui/format';
import { Ago, Meter, Switch } from '@genhttp-lambda/kit/ui/ui';
import { useEditorT } from '../../i18n';
import { kindOf, useControl } from '../context';
import { CapabilityIcon, askable, useCapabilityWords } from './words';

/** The colours of the pill beside a capability's name, by where it stands. */
const TONES: Record<LambdaCapability['state'], string> = {
  Active: 'bg-emerald-500/10 text-emerald-700 dark:text-emerald-400',
  Available: 'bg-slate-400/10 text-slate-600 dark:text-slate-400',
  Requestable: 'bg-sky-500/10 text-sky-700 dark:text-sky-400',
  Pending: 'bg-amber-500/10 text-amber-700 dark:text-amber-400',
  Denied: 'bg-red-500/10 text-red-700 dark:text-red-400',
  Unavailable: 'bg-slate-400/10 text-slate-500',
};

/**
 * One capability in the full view: what it is, where it stands and why,
 * whether the code uses it, how full it is where it stores data - and the
 * one action that fits. Every capability is drawn the same way, so one the
 * site adds looks like the platform's own.
 */
export function CapabilityRow({ capability, readOnly, busy, onSwitchOn, onSwitchOff, onAsk, onWithdraw, onGiveUp }: {
  capability: LambdaCapability;
  readOnly: boolean;
  busy: boolean;
  onSwitchOn: (name: string) => void;
  onSwitchOff: () => void;
  onAsk: () => void;
  onWithdraw: () => void;
  onGiveUp: () => void;
}) {
  const control = useControl();
  const t = useEditorT();
  const said = t.capabilities;
  const words = useCapabilityWords()(capability, false);
  const id = `capability-${capability.id}`;

  const c = capability;
  const on = c.on === true;
  const granted = c.state === 'Active' || c.state === 'Available';

  const tierName = (tier: string) =>
    tier === control.lambda.tier
      ? control.lambda.tierPolicy.label ?? t.shared.tiers[tier] ?? tier
      : tier === control.lambda.tierPolicy.above
        ? control.lambda.tierPolicy.aboveLabel ?? t.shared.tiers[tier] ?? tier
        : t.shared.tiers[tier] ?? tier;

  const pill = c.state === 'Active'
    ? (c.stateful ? said.states.active : said.states.allowed)
    : said.states[c.state.toLowerCase() as keyof typeof said.states];

  /** Why it stands as it does, under its summary. */
  const why: ReactNode = c.status === 'Allowed'
    ? said.allowedAgo(<Ago at={c.changed} />)
    : c.status === 'Requested'
      ? said.requestedAgo(<Ago at={c.changed} />)
      : c.status === 'Declined'
        ? said.declinedAgo(<Ago at={c.changed} />)
        : c.state === 'Unavailable'
          ? (c.offeredIn.length > 0 ? said.offeredIn(c.offeredIn.map(tierName).join(', ')) : said.offeredNowhere)
          : c.rule === 'Allow'
            ? said.byTier(tierName(control.lambda.tier))
            : null;

  const kind = kindOf(c.id);

  return (
    <li className={`surface p-4 ${granted || on ? '' : 'bg-slate-50 dark:bg-ink-900'}`}>
      <div className="flex items-start gap-4">
        <span
          className={`mt-0.5 flex h-9 w-9 shrink-0 items-center justify-center ${
            c.state === 'Active' ? 'bg-accent-500/10 text-accent-600 dark:text-accent-400' : 'bg-slate-400/10 text-slate-400'
          }`}
        >
          <CapabilityIcon id={c.id} className="h-[18px] w-[18px]" />
        </span>

        <div className="min-w-0 flex-1">
          <div className="flex flex-wrap items-center gap-2">
            <h2 id={id} className="text-[15px] font-medium">{words.name}</h2>
            <span className={`rounded-full px-2 py-0.5 text-[11px] font-medium ${TONES[c.state]}`}>{pill}</span>
            {c.uses && <Uses capability={c} />}
          </div>

          <p className="mt-1 max-w-2xl text-[13px] text-slate-500">{words.summary}</p>

          {why && <p className="mt-1 text-[13px] text-slate-600 dark:text-slate-400">{why}</p>}

          {c.stateful && on && !granted && (
            <p className="mt-2 flex max-w-2xl items-start gap-2 text-[13px] text-amber-700 dark:text-amber-400">
              <IconAlert className="mt-0.5 h-4 w-4 shrink-0" />
              {said.kept}
            </p>
          )}

          {c.stateful && on && c.data && <Held capability={c} />}

          {c.quota && (granted || c.quota.used > 0) && <Quota capability={c} />}

          {(c.purpose || c.note) && (
            <dl className={`mt-3 grid max-w-2xl gap-3 text-[13px] ${c.purpose && c.note ? 'sm:grid-cols-2' : ''}`}>
              {c.purpose && <Said label={said.purposeSaid}>{c.purpose}</Said>}
              {c.note && <Said label={said.operatorSaid}>{c.note}</Said>}
            </dl>
          )}

          {c.id === 'connectivity' && <Connecting />}

          {c.disclosure && <Disclosure disclosure={c.disclosure} />}

          {kind && on && (
            <button type="button" onClick={() => control.openData(kind)} className="mt-3 inline-flex items-center gap-1 text-[13px] text-accent-600 hover:underline dark:text-accent-400">
              {said.open(words.name)}
              <IconChevronRight className="h-3.5 w-3.5" />
            </button>
          )}
        </div>

        {!readOnly && (
          <div className="flex shrink-0 flex-col items-end gap-2 sm:flex-row sm:items-center">
            {busy && <IconSpinner className="h-4 w-4 text-slate-400" />}

            {/* what stores data is switched: on where it may be used, off whenever it holds something */}
            {c.stateful && (on || c.state === 'Available') && (
              <>
                <span className="sr-only">{said.switchLabel(words.name)}</span>
                <Switch on={on} onToggle={() => !busy && (on ? onSwitchOff() : onSwitchOn(words.name))} labelledBy={id} />
              </>
            )}

            {askable(c) && (
              <button type="button" onClick={onAsk} disabled={busy} className="btn-ghost !px-3 !py-1.5 text-[13px]">
                {c.state === 'Denied' ? said.askAgain : said.ask}
              </button>
            )}

            {c.state === 'Pending' && (
              <>
                <button type="button" onClick={onAsk} disabled={busy} className="btn-ghost !px-3 !py-1.5 text-[13px]">{said.editRequest}</button>
                <button type="button" onClick={onWithdraw} disabled={busy} className="btn-ghost !px-3 !py-1.5 text-[13px]">{said.withdraw}</button>
              </>
            )}

            {/* what the operator allowed - not the tier - may be given up; one storing data is switched off instead */}
            {!c.stateful && c.status === 'Allowed' && c.rule !== 'Allow' && (
              <button type="button" onClick={onGiveUp} disabled={busy} className="btn-ghost !px-3 !py-1.5 text-[13px]">{said.giveUp}</button>
            )}
          </div>
        )}
      </div>
    </li>
  );
}

/** Whether the code uses it - and, where it cannot as things stand, that it fails. */
function Uses({ capability }: { capability: LambdaCapability }) {
  const said = useEditorT().capabilities;

  if (capability.state === 'Active') {
    return (
      <span className="inline-flex items-center gap-1 text-[11px] text-slate-500" title={said.used}>
        <IconCode className="h-3.5 w-3.5" />
        {said.used}
      </span>
    );
  }

  const why = capability.state === 'Available' ? said.usedButOff : said.usedButMissing;

  return (
    <span className="inline-flex items-center gap-1 text-[11px] font-medium text-amber-700 dark:text-amber-400" title={why}>
      <IconAlert className="h-3.5 w-3.5" />
      {said.used}
      <span className="sr-only">{why}</span>
    </span>
  );
}

/** How full one that stores data is: in room, or in things, where it counts those. */
function Held({ capability }: { capability: LambdaCapability }) {
  const t = useEditorT();
  const data = capability.data!;
  const counted = t.data.kinds[capability.id]?.count(data.items) ?? String(data.items);

  return (
    <div className="mt-3 max-w-lg">
      {data.maxItems != null ? (
        <Meter label={counted} used={data.items} of={data.maxItems} format={String} />
      ) : data.quotaBytes > 0 ? (
        <Meter label={counted} used={data.usedBytes} of={data.quotaBytes} format={bytes} />
      ) : (
        <p className="text-[13px] text-slate-600 dark:text-slate-400">{counted}</p>
      )}
    </div>
  );
}

/** Today's UTC daily query quota usage and reset for a quota-governed capability. */
function Quota({ capability }: { capability: LambdaCapability }) {
  const said = useEditorT().capabilities.quota;
  const quota = capability.quota!;

  return (
    <div className="mt-3 max-w-lg">
      {quota.limit != null && quota.limit > 0 ? (
        <Meter label={said.today} used={quota.used} of={quota.limit} format={String} />
      ) : quota.limit === 0 ? (
        <p className="text-[13px] text-slate-600 dark:text-slate-400">{said.disallowed}</p>
      ) : (
        <p className="text-[13px] text-slate-600 dark:text-slate-400">{said.unlimited(quota.used)}</p>
      )}
      <p className="mt-1 text-xs text-slate-500">{said.resets}</p>
    </div>
  );
}

/** Provider disclosure for a capability backed by an external or host-configured agent system. */
function Disclosure({ disclosure }: { disclosure: NonNullable<LambdaCapability['disclosure']> }) {
  const said = useEditorT().capabilities.disclosure;

  return (
    <details className="mt-3 max-w-2xl text-[13px]">
      <summary className="cursor-pointer text-slate-600 hover:text-slate-900 dark:text-slate-400 dark:hover:text-slate-200">
        {said.title}
      </summary>
      <p className="mt-2 text-slate-600 dark:text-slate-400">
        {disclosure.vendor ? said.poweredByVendor(disclosure.agent, disclosure.vendor) : said.poweredBy(disclosure.agent)}
      </p>
      {disclosure.destinations.length > 0 && (
        <ul className="mt-2 space-y-1 pl-4 text-slate-600 dark:text-slate-400">
          {disclosure.destinations.map((dest) => (
            <li key={`${dest.name}-${dest.address}`} className="list-disc">
              <span className="font-medium">{dest.name}</span> ({dest.address}) — {dest.what}
            </li>
          ))}
        </ul>
      )}
    </details>
  );
}

/** What counts as connecting to other servers, and what does not - opened where somebody wonders. */
function Connecting() {
  const said = useEditorT().capabilities.connecting;

  return (
    <details className="mt-3 max-w-2xl text-[13px]">
      <summary className="cursor-pointer text-slate-600 hover:text-slate-900 dark:text-slate-400 dark:hover:text-slate-200">{said.title}</summary>
      <ul className="mt-2 space-y-1 pl-4 text-slate-600 dark:text-slate-400">
        {said.covers.map((item) => (
          <li key={item} className="list-disc">{item}</li>
        ))}
      </ul>
      <p className="mt-2 leading-relaxed text-slate-500">{said.notCovered}</p>
    </details>
  );
}

function Said({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="min-w-0">
      <dt className="text-xs text-slate-500">{label}</dt>
      <dd className="mt-1 whitespace-pre-line break-words border-l-2 border-slate-200 pl-3 text-slate-700 dark:border-ink-700 dark:text-slate-300">
        {children}
      </dd>
    </div>
  );
}

/** Asks before switching one that stores data off, which deletes what it stored. */
export function SwitchOffDialog({ capability, online, onClose, onConfirm }: {
  capability: LambdaCapability | null;
  online: boolean;
  onClose: () => void;
  onConfirm: (capability: LambdaCapability, name: string) => void;
}) {
  const t = useEditorT();
  const said = t.capabilities;
  const wordsOf = useCapabilityWords();

  const name = capability ? wordsOf(capability, false).name : '';
  const data = capability?.data;
  const counted = data && capability ? t.data.kinds[capability.id]?.count(data.items) ?? String(data.items) : null;

  return (
    <Dialog
      title={said.confirmOff(name)}
      open={capability !== null}
      onClose={onClose}
      footer={
        <>
          <button type="button" onClick={onClose} className="btn-ghost">{said.keep}</button>
          <button type="button" className="btn-danger" onClick={() => capability && onConfirm(capability, name)}>{said.deleteAndOff}</button>
        </>
      }
    >
      <p className="text-slate-600 dark:text-slate-400">
        {data == null
          ? said.confirmText
          : data.items > 0 || data.usedBytes > 0
            ? said.confirmCount([counted, data.usedBytes > 0 ? bytes(data.usedBytes) : null].filter(Boolean).join(', '))
            : said.confirmEmpty}
      </p>
      {capability?.uses && online && (
        <p className="mt-3 flex gap-2 text-amber-700 dark:text-amber-400">
          <IconAlert className="mt-0.5 h-4 w-4 shrink-0" />
          {said.inUse}
        </p>
      )}
    </Dialog>
  );
}

/** Asks before giving up what the site operator allowed. */
export function GiveUpDialog({ capability, onClose, onConfirm }: {
  capability: LambdaCapability | null;
  onClose: () => void;
  onConfirm: (capability: LambdaCapability, name: string) => void;
}) {
  const said = useEditorT().capabilities;
  const wordsOf = useCapabilityWords();

  const name = capability ? wordsOf(capability, false).name : '';

  return (
    <Dialog
      title={said.giveUpTitle(name)}
      open={capability !== null}
      onClose={onClose}
      footer={
        <>
          <button type="button" onClick={onClose} className="btn-ghost">{said.giveUpKeep}</button>
          <button type="button" className="btn-danger" onClick={() => capability && onConfirm(capability, name)}>{said.giveUpConfirm}</button>
        </>
      }
    >
      <p className="text-sm text-slate-600 dark:text-slate-400">{said.giveUpText}</p>
    </Dialog>
  );
}
