import { useCallback, useEffect, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';

import { api, refusedToken, type AdminCapability, type AdminCapabilityRequest, type AdminCapabilityRequests } from '@genhttp-lambda/kit/api';
import { useToast } from '@genhttp-lambda/kit/components/Toast';
import { Ago, Empty, Section, StatusBadge, TierBadge } from '@genhttp-lambda/kit/ui/ui';
import { CapabilityIcon, Chip, DecisionDialog, UsedChip, type Decided } from './capabilities';
import type { Access } from './context';
import { BlockedBadge } from './LambdaDetail';
import { AllClear, Reading, Select } from './parts';

/**
 * The requests of lambdas for what their tier lets their owners ask for -
 * to connect to other servers, to keep records, or one of the
 * installation's own capabilities - in one inbox, and what was decided.
 *
 * The longest waiting first, each with what its owner said it is for,
 * whether its code uses it already and the two answers; allowing one that
 * keeps data may give the lambda room of its own in the same step. What was
 * decided stays listed below, the newest first, to be looked at again and
 * taken back. Narrowed to one capability by `?capability=`, which the
 * capabilities' matrix links to.
 *
 * Under the lambdas rather than security: asking for a capability is not
 * about safety as such, and the queue is about lambdas.
 */
export function RequestsSection({ access }: { access: Access }) {
  const { token, deny, changed } = access;

  const toast = useToast();
  const [params, setParams] = useSearchParams();
  const only = params.get('capability') ?? '';

  const [listing, setListing] = useState<AdminCapabilityRequests | null>(null);
  const [capabilities, setCapabilities] = useState<AdminCapability[]>([]);
  const [failure, setFailure] = useState<string | null>(null);
  const [deciding, setDeciding] = useState<{ target: Decided; allow: boolean } | null>(null);

  const load = useCallback(async () => {
    try {
      const [requests, installed] = await Promise.all([api.admin.capabilityRequests(token, only || null), api.admin.capabilities(token)]);

      setListing(requests);
      setCapabilities(installed);
      setFailure(null);
    } catch (error) {
      if (refusedToken(error)) {
        deny();
      } else {
        setFailure('Could not load requests.');
      }
    }
  }, [token, deny, only]);

  useEffect(() => {
    load();
  }, [load]);

  const requested = listing?.requested ?? [];
  const decided = listing?.decided ?? [];

  // only what some lambda may ask for is worth narrowing to
  const askable = capabilities.filter((c) => Object.values(c.rules).includes('Ask') || (c.counted?.pending ?? 0) > 0);

  const target = (entry: AdminCapabilityRequest): Decided => ({
    publicKey: entry.publicKey,
    id: entry.capability,
    name: entry.name,
    stateful: entry.stateful,
    status: entry.status,
    granted: entry.granted,
    purpose: entry.purpose,
    uses: entry.uses,
    chooses: capabilities.find((c) => c.id === entry.capability)?.chooses,
  });

  return (
    <Section
      title="Requests"
      hint="Lambdas whose tier lets their owner ask for a capability submit requests here, saying what for. Decisions apply on the next request; declining or revoking never deletes data."
      actions={
        askable.length > 1 && (
          <Select
            label="Capability"
            value={only}
            options={[{ value: '', label: 'All capabilities' }, ...askable.map((c) => ({ value: c.id, label: c.name }))]}
            onChange={(value) => setParams(value ? { capability: value } : {}, { replace: true })}
          />
        )
      }
    >
      {listing === null ? (
        <Reading what="requests" failure={failure} />
      ) : (
        <>
          <h2 className="text-sm font-medium">
            Pending review {requested.length > 0 && <span className="ml-1 text-slate-500">{requested.length}</span>}
          </h2>

          {requested.length === 0 ? (
            <div className="mt-3">
              <AllClear>No pending requests. Owners request capabilities in the editor, agents through request_capability.</AllClear>
            </div>
          ) : (
            <ul className="mt-3 space-y-3">
              {requested.map((entry) => (
                <li key={`${entry.publicKey}-${entry.capability}`} className="surface border-amber-500/30 p-4">
                  <div className="flex flex-wrap items-start gap-x-4 gap-y-3">
                    <div className="min-w-0 flex-1 basis-72">
                      <p className="flex flex-wrap items-center gap-2">
                        <span className="inline-flex items-center gap-1.5 text-sm font-medium">
                          <CapabilityIcon id={entry.capability} className="h-4 w-4 text-slate-500" />
                          {entry.name}
                        </span>
                        <span className="text-slate-400" aria-hidden="true">·</span>
                        <Link to={`/admin/lambdas/${encodeURIComponent(entry.publicKey)}`} className="font-mono text-sm text-accent-600 hover:underline dark:text-accent-400">
                          {entry.publicKey}
                        </Link>
                        {entry.blocked ? <BlockedBadge /> : <StatusBadge version={entry.activeVersion} />}
                        <TierBadge tier={entry.tier} />
                        {entry.uses && <UsedChip />}
                      </p>

                      {entry.purpose ? (
                        <blockquote className="mt-2 whitespace-pre-line break-words border-l-2 border-amber-500/40 pl-3 text-sm text-slate-700 dark:text-slate-300">
                          {entry.purpose}
                        </blockquote>
                      ) : (
                        <p className="mt-2 text-[13px] text-slate-500">No purpose given.</p>
                      )}

                      <p className="mt-2 text-[12px] text-slate-500">
                        Asked {entry.changed ? <Ago at={entry.changed} /> : 'some time ago'}
                      </p>
                    </div>

                    {!entry.blocked && (
                      <div className="flex shrink-0 gap-1.5">
                        <button type="button" onClick={() => setDeciding({ target: target(entry), allow: true })} className="btn-primary !px-3 !py-1.5 text-[13px]">
                          Allow…
                        </button>
                        <button type="button" onClick={() => setDeciding({ target: target(entry), allow: false })} className="btn-ghost !px-3 !py-1.5 text-[13px]">
                          Decline…
                        </button>
                      </div>
                    )}
                  </div>
                </li>
              ))}
            </ul>
          )}

          <h2 className="mt-10 text-sm font-medium">
            Decided {decided.length > 0 && <span className="ml-1 text-slate-500">{decided.length}</span>}
          </h2>
          <p className="mt-1 text-[13px] text-slate-500">
            Your decisions, newest first. Lambdas that have a capability by their tier’s rule are listed only where you decided otherwise.
          </p>

          {decided.length === 0 ? (
            <Empty>No decisions yet.</Empty>
          ) : (
            <div className="surface mt-3 overflow-x-auto">
              <table className="w-full text-left text-[13px]">
                <thead className="text-xs text-slate-500">
                  <tr className="border-b border-slate-200 dark:border-ink-800">
                    <th className="px-4 py-2 font-medium">Lambda</th>
                    <th className="px-4 py-2 font-medium">Capability</th>
                    <th className="w-full min-w-64 px-4 py-2 font-medium">Purpose and note</th>
                    <th className="px-4 py-2 font-medium">Decided</th>
                    <th className="px-4 py-2 text-right font-medium" />
                  </tr>
                </thead>
                <tbody>
                  {decided.map((entry) => (
                    <tr key={`${entry.publicKey}-${entry.capability}`} className="border-b border-slate-200 align-top last:border-0 dark:border-ink-800">
                      <td className="whitespace-nowrap px-4 py-2.5">
                        <Link to={`/admin/lambdas/${encodeURIComponent(entry.publicKey)}`} className="font-mono text-accent-600 hover:underline dark:text-accent-400">
                          {entry.publicKey}
                        </Link>
                        <span className="ml-2 inline-flex gap-1.5 align-middle">
                          <TierBadge tier={entry.tier} />
                        </span>
                      </td>
                      <td className="whitespace-nowrap px-4 py-2.5">
                        <span className="inline-flex items-center gap-1.5">
                          <CapabilityIcon id={entry.capability} className="h-3.5 w-3.5 text-slate-500" />
                          {entry.name}
                        </span>
                        <span className="ml-2 align-middle">
                          {entry.status === 'Allowed'
                            ? <Chip tone="bg-emerald-500/10 text-emerald-700 dark:text-emerald-400">Allowed</Chip>
                            : <Chip tone="bg-red-500/10 text-red-600 dark:text-red-400">Declined</Chip>}
                        </span>
                      </td>
                      <td className="min-w-64 px-4 py-2.5 text-slate-600 dark:text-slate-400">
                        <span className="line-clamp-2 break-words" title={entry.purpose ?? undefined}>
                          {entry.purpose ?? <span className="text-slate-400">Decided without a request</span>}
                        </span>
                        {entry.note && <span className="mt-0.5 block text-[12px] text-slate-500">Note: “{entry.note}”</span>}
                      </td>
                      <td className="whitespace-nowrap px-4 py-2.5 text-slate-500">{entry.changed ? <Ago at={entry.changed} /> : '—'}</td>
                      <td className="whitespace-nowrap px-4 py-2.5 text-right">
                        {!entry.blocked && (
                          <button
                            type="button"
                            onClick={() => setDeciding({ target: target(entry), allow: entry.status !== 'Allowed' })}
                            className="btn-ghost !px-2 !py-1 text-xs"
                          >
                            {entry.status === 'Allowed' ? 'Revoke…' : 'Allow…'}
                          </button>
                        )}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </>
      )}

      <DecisionDialog
        token={token}
        target={deciding?.target ?? null}
        allow={deciding?.allow ?? null}
        onClose={() => setDeciding(null)}
        onDecided={(_, allow) => {
          const shown = deciding?.target;

          toast(allow ? `Allowed ${shown?.name} for “${shown?.publicKey}”.` : `Declined ${shown?.name} for “${shown?.publicKey}”.`, 'success');
          setDeciding(null);
          changed?.();
          load();
        }}
        deny={deny}
        failed={(message) => toast(message, 'error')}
      />
    </Section>
  );
}
