import type { LambdaCapability } from '@genhttp-lambda/kit/api';
import { IconSpinner } from '@genhttp-lambda/kit/components/Icons';
import { useEditorT } from '../../i18n';
import { CapabilityIcon, askable, useCapabilityWords } from './words';

/**
 * The order the simple view lists them in: what the app uses, then what
 * waits for or needs a word from the site operator, then what is there for
 * the asking, and last what it cannot have - so what is true of the app
 * comes before what could be.
 */
const ORDER: Record<LambdaCapability['state'], number> = {
  Active: 0,
  Pending: 1,
  Denied: 2,
  Requestable: 3,
  Available: 4,
  Unavailable: 5,
};

/** The dot before where it stands. */
const DOTS: Record<LambdaCapability['state'], string> = {
  Active: 'bg-emerald-500',
  Available: 'bg-slate-300 dark:bg-ink-700',
  Requestable: 'bg-sky-500',
  Pending: 'bg-amber-500',
  Denied: 'bg-red-500',
  Unavailable: 'bg-slate-300 dark:bg-ink-700',
};

/**
 * What the app can do and what it cannot, for somebody who does not write
 * code: each capability by what it is to them, where it stands in a few
 * words, what they and the site operator said - and asking, or taking a
 * request back. No switches and nothing about code: what the app needs is
 * switched on by the agent, and what the operator decides is asked for.
 */
export function SimpleCapabilities({ list, readOnly, busy, onAsk, onTakeBack }: {
  list: LambdaCapability[];
  readOnly: boolean;
  busy: string | null;
  onAsk: (capability: LambdaCapability) => void;
  onTakeBack: (capability: LambdaCapability) => void;
}) {
  const said = useEditorT().capabilities.simple;
  const wordsOf = useCapabilityWords();

  // what the app has and does not use is ready for it, as far as its owner
  // is concerned: the workspace is there from the start, used or not
  const shown = (c: LambdaCapability): LambdaCapability['state'] => (c.state === 'Active' && !c.uses ? 'Available' : c.state);

  const sorted = [...list].sort((a, b) => ORDER[shown(a)] - ORDER[shown(b)]);

  const where: Record<LambdaCapability['state'], string> = {
    Active: said.using,
    Available: said.ready,
    Requestable: said.canAsk,
    Pending: said.waiting,
    Denied: said.declined,
    Unavailable: said.notHere,
  };

  return (
    <div className="max-w-2xl">
      <p className="mb-5 text-[13px] text-slate-600 dark:text-slate-400">{said.intro}</p>

      <ul className="surface divide-y divide-slate-200 dark:divide-ink-800">
        {sorted.map((c) => {
          const state = shown(c);
          const words = wordsOf(c, true);

          return (
            <li key={c.id} className={`flex items-start gap-3 px-4 py-3.5 ${state === 'Unavailable' ? 'opacity-70' : ''}`}>
              <CapabilityIcon id={c.id} className="mt-0.5 h-[18px] w-[18px] shrink-0 text-slate-400" />

              <div className="min-w-0 flex-1">
                <h2 className="text-sm font-medium">{words.name}</h2>
                <p className="mt-0.5 text-[13px] text-slate-500">{words.summary}</p>
                <p className="mt-1.5 flex items-center gap-2 text-[13px] text-slate-700 dark:text-slate-300">
                  <span className={`h-1.5 w-1.5 shrink-0 rounded-full ${DOTS[state]}`} />
                  {where[state]}
                </p>

                {c.quota && (c.state === 'Active' || c.state === 'Available' || c.quota.used > 0) && (
                  <p className="mt-1 text-xs text-slate-500">
                    {c.quota.limit != null && c.quota.limit > 0
                      ? said.quotaUsed(c.quota.used, c.quota.limit)
                      : c.quota.limit === 0
                        ? said.quotaDisallowed
                        : said.quotaUnlimited(c.quota.used)}
                    {' · '}
                    {said.quotaResets}
                  </p>
                )}

                {c.disclosure && (
                  <details className="mt-1.5 text-xs text-slate-500">
                    <summary className="cursor-pointer hover:text-slate-700 dark:hover:text-slate-300">
                      {c.disclosure.vendor
                        ? said.disclosureVendor(c.disclosure.agent, c.disclosure.vendor)
                        : said.disclosure(c.disclosure.agent)}
                    </summary>
                    {c.disclosure.destinations.length > 0 && (
                      <ul className="mt-1 space-y-0.5 pl-4">
                        {c.disclosure.destinations.map((dest) => (
                          <li key={`${dest.name}-${dest.address}`} className="list-disc">
                            {dest.name} ({dest.address}) — {dest.what}
                          </li>
                        ))}
                      </ul>
                    )}
                  </details>
                )}

                {(c.state === 'Pending' || c.state === 'Denied') && (c.purpose || c.note) && (
                  <div className="mt-2 space-y-1 text-[13px]">
                    {c.purpose && c.state === 'Pending' && (
                      <p className="break-words"><span className="text-slate-500">{said.youSaid}: </span>{c.purpose}</p>
                    )}
                    {c.note && (
                      <p className="break-words"><span className="text-slate-500">{said.theySaid}: </span>{c.note}</p>
                    )}
                  </div>
                )}
              </div>

              {!readOnly && (
                <div className="flex shrink-0 items-center gap-2">
                  {busy === c.id && <IconSpinner className="h-4 w-4 text-slate-400" />}
                  {askable(c) && (
                    <button type="button" onClick={() => onAsk(c)} className="btn-ghost !px-3 !py-1.5 text-[13px]">
                      {c.state === 'Denied' ? said.askAgain : said.ask}
                    </button>
                  )}
                  {c.state === 'Pending' && (
                    <button type="button" onClick={() => onTakeBack(c)} disabled={busy === c.id} className="btn-ghost !px-3 !py-1.5 text-[13px]">
                      {said.takeBack}
                    </button>
                  )}
                </div>
              )}
            </li>
          );
        })}
      </ul>
    </div>
  );
}
