import { useEffect, useState, type ReactNode } from 'react';
import { Link } from 'react-router-dom';

import { ApiError, api, isDemo, refusedToken, type AdminLambdaDetail, type LambdaCapability } from '@genhttp-lambda/kit/api';
import { Dialog } from '@genhttp-lambda/kit/components/Dialog';
import { IconSpinner } from '@genhttp-lambda/kit/components/Icons';
import { useToast } from '@genhttp-lambda/kit/components/Toast';
import { Ago } from '@genhttp-lambda/kit/ui/ui';
import { CapabilityIcon, DecisionDialog, StateChip, UsedChip, type Decided } from './capabilities';
import { Action, Card, actionButton, bytes, plural } from './parts';

const MB = 1024 * 1024;

/**
 * Where a lambda stands with every capability: whether it may use it and
 * why - its tier's rule, or a decision - whether it has it, whether its code
 * uses it, and what it keeps of it; with the operator's decision beside each.
 *
 * Deciding never touches what the lambda keeps: switching a capability off,
 * which deletes, is its owner's alone.
 */
export function CapabilitiesCard({ token, detail, onChanged, deny }: {
  token: string;
  detail: AdminLambdaDetail;
  onChanged: (detail: AdminLambdaDetail) => void;
  deny: () => void;
}) {
  const toast = useToast();
  const [deciding, setDeciding] = useState<{ target: Decided; allow: boolean } | null>(null);

  const { lambda, summary } = detail;
  const capabilities = detail.capabilities ?? [];

  // a demo is the installation's to set up, and a blocked lambda is frozen
  const decides = !isDemo(lambda.tier) && detail.block == null;

  const target = (c: LambdaCapability): Decided => ({
    publicKey: lambda.publicKey,
    id: c.id,
    name: c.name,
    stateful: c.stateful,
    status: c.status,
    granted: c.state === 'Active' || c.state === 'Available',
    purpose: c.purpose,
    uses: c.uses === true,
    chooses: c.chooses,
  });

  return (
    <Card title="Capabilities" hint="What it may use beyond its code, by its tier’s rule or your decision. Deciding never deletes its data." flush>
      {capabilities.length === 0 ? (
        <p className="px-4 py-6 text-[13px] text-slate-500">No capabilities are installed.</p>
      ) : (
        <ul className="divide-y divide-grey-300 dark:divide-ink-800">
          {capabilities.map((c) => {
            const granted = c.state === 'Active' || c.state === 'Available';

            return (
              <li key={c.id} className="flex flex-wrap items-start gap-x-3 gap-y-2 px-4 py-3 text-[13px]">
                <CapabilityIcon id={c.id} className="mt-0.5 h-4 w-4 shrink-0 text-slate-500" />
                <div className="min-w-0 flex-1 basis-48">
                  <p className="flex flex-wrap items-center gap-1.5">
                    <span className="font-medium">{c.name}</span>
                    <StateChip state={c.state} />
                    {c.uses && <UsedChip />}
                  </p>
                  <p className="mt-0.5 text-xs text-slate-500">
                    <Why capability={c} />
                    <Holds capability={c} storage={summary?.storage} />
                    {c.quota && (
                      <>
                        {' · '}
                        today: {c.quota.used} / {c.quota.limit == null ? 'unlimited' : c.quota.limit}
                        {c.quota.own && ' (own limit)'}
                      </>
                    )}
                  </p>
                  {c.purpose && (c.status === 'Requested' || c.status === 'Declined') && (
                    <p className="mt-1 whitespace-pre-line break-words text-xs text-slate-600 dark:text-slate-400">Purpose: “{c.purpose}”</p>
                  )}
                  {c.note && <p className="mt-0.5 break-words text-xs text-slate-500">Your note: “{c.note}”</p>}
                </div>

                {decides && c.state !== 'Unavailable' && (
                  <div className="flex shrink-0 gap-1.5">
                    {!granted && (
                      <button type="button" onClick={() => setDeciding({ target: target(c), allow: true })}
                              className={`${c.state === 'Pending' ? 'btn-primary' : 'btn-ghost'} !px-2.5 !py-1 text-xs`}>
                        Allow…
                      </button>
                    )}
                    {(granted || c.state === 'Pending') && (
                      <button type="button" onClick={() => setDeciding({ target: target(c), allow: false })} className="btn-ghost !px-2.5 !py-1 text-xs">
                        {granted ? 'Revoke…' : 'Decline…'}
                      </button>
                    )}
                  </div>
                )}
              </li>
            );
          })}
        </ul>
      )}

      <DecisionDialog
        token={token}
        target={deciding?.target ?? null}
        allow={deciding?.allow ?? null}
        room={{ bytes: lambda.dataBytes ?? lambda.tierPolicy.dataBytes, own: lambda.dataBytes != null }}
        onClose={() => setDeciding(null)}
        onDecided={(next, allow) => {
          const shown = deciding?.target;

          onChanged(next);
          setDeciding(null);
          toast(allow ? `Allowed ${shown?.name} for “${lambda.publicKey}”.` : `Declined ${shown?.name} for “${lambda.publicKey}”.`, 'success');
        }}
        deny={deny}
        failed={(message) => toast(message, 'error')}
      />
    </Card>
  );
}

/** Why it may use a capability or not: its tier's rule, or what was asked and decided. */
function Why({ capability: c }: { capability: LambdaCapability }) {
  switch (c.status) {
    case 'Requested':
      return <>Requested {c.changed ? <Ago at={c.changed} /> : null}</>;
    case 'Allowed':
      return <>Allowed by you {c.changed ? <Ago at={c.changed} /> : null}</>;
    case 'Declined':
      return <>Declined by you {c.changed ? <Ago at={c.changed} /> : null}</>;
    default:
      return c.state === 'Unavailable'
        ? <>Not offered in its tier{c.offeredIn.length > 0 ? ` (offered in ${c.offeredIn.join(', ')})` : ''}</>
        : <>Tier rule: {c.rule}</>;
  }
}

/** What it keeps of a capability that keeps data, and what the code waits for of the secrets. */
function Holds({ capability: c, storage }: { capability: LambdaCapability; storage?: NonNullable<AdminLambdaDetail['summary']>['storage'] }) {
  if (!c.stateful || !c.data) {
    return null;
  }

  const missing = storage?.missingSecrets ?? [];

  const kept: ReactNode = c.id === 'database'
    ? `${plural(c.data.items, 'table')} · ${bytes(c.data.usedBytes)}`
    : c.id === 'workspace'
      ? <>{plural(c.data.items, 'file')} · {bytes(c.data.usedBytes)}{storage?.servesWorkspace && ' · served publicly'}</>
      : c.id === 'secrets'
        ? <>{plural(c.data.items, 'secret')}{missing.length > 0 && <span className="text-amber-600 dark:text-amber-400"> · missing {missing.join(', ')}</span>}</>
        : `${plural(c.data.items, 'item')} · ${bytes(c.data.usedBytes)}`;

  // what a lambda kept of what it may no longer use stays: the operator should know it is there
  const stays = c.on && c.state !== 'Active' && c.state !== 'Available';

  return (
    <>
      {' · '}
      {c.on ? kept : 'off'}
      {stays && <span className="text-amber-600 dark:text-amber-400"> · kept without permission</span>}
    </>
  );
}

/**
 * The room its data may take - the database and the workspace together, for
 * every capability that keeps data - as its tier gives it or as the operator
 * set it for this lambda alone, which holds whatever tier it moves to.
 */
export function DataAllowanceAction({ token, detail, onChanged, deny }: {
  token: string;
  detail: AdminLambdaDetail;
  onChanged: (detail: AdminLambdaDetail) => void;
  deny: () => void;
}) {
  const toast = useToast();

  const [open, setOpen] = useState(false);
  const [value, setValue] = useState('');
  const [busy, setBusy] = useState(false);

  const { lambda } = detail;
  const tier = lambda.tierPolicy.dataBytes;
  const own = lambda.dataBytes ?? null;

  useEffect(() => {
    if (open) {
      setValue(own != null ? String(Math.round((own / MB) * 100) / 100) : '');
    }
  }, [open, own]);

  const megabytes = Number(value.trim());
  const valid = value.trim() !== '' && Number.isFinite(megabytes) && megabytes > 0;

  async function save(bytes: number | null) {
    setBusy(true);

    try {
      onChanged(await api.admin.changeDataLimit(token, lambda.publicKey, bytes));
      setOpen(false);
      toast(bytes == null ? `“${lambda.publicKey}” has its tier’s data allowance again.` : `Changed the data allowance of “${lambda.publicKey}”.`, 'success');
    } catch (error) {
      if (refusedToken(error) && !(error as ApiError).kind) {
        deny();
      } else {
        toast(error instanceof ApiError ? error.message : 'Could not change the data allowance.', 'error');
      }
    } finally {
      setBusy(false);
    }
  }

  const demo = isDemo(lambda.tier);

  return (
    <Action
      label="Data allowance"
      state={own != null ? <>{bytes(own)} <span className="text-slate-500">(its own; tier {bytes(tier)})</span></> : <>{bytes(tier)} <span className="text-slate-500">(its tier’s)</span></>}
      note={demo ? 'Demo tiers are managed automatically.' : undefined}
    >
      {!demo && (
        <button type="button" onClick={() => setOpen(true)} className={`btn-ghost ${actionButton}`}>
          Change…
        </button>
      )}

      <Dialog
        title={`Data allowance of “${lambda.publicKey}”`}
        open={open}
        onClose={() => setOpen(false)}
        footer={
          <>
            {own != null && (
              <button type="button" onClick={() => save(null)} disabled={busy} className="btn-ghost mr-auto">
                Use tier’s
              </button>
            )}
            <button type="button" onClick={() => setOpen(false)} className="btn-ghost">Cancel</button>
            <button type="button" onClick={() => save(Math.round(megabytes * MB))} disabled={busy || !valid} className="btn-primary">
              {busy && <IconSpinner />}
              Save
            </button>
          </>
        }
      >
        <p className="text-sm text-slate-600 dark:text-slate-400">
          The room its database and workspace may take together, in place of its tier’s {bytes(tier)}. It holds whatever tier the lambda moves to.
          Lowering it never deletes data: new writes are refused until usage drops below it. The tiers’ allowances are under{' '}
          <Link to="/admin/limits" className="text-accent-600 hover:underline dark:text-accent-400">Limits</Link>.
        </p>
        <label className="mt-4 block text-[13px] font-medium" htmlFor="data-allowance">Allowance</label>
        <div className="mt-1 flex items-center gap-2">
          <input
            id="data-allowance"
            inputMode="decimal"
            value={value}
            onChange={(event) => setValue(event.target.value)}
            placeholder={String(Math.round((tier / MB) * 100) / 100)}
            className={`field w-32 text-sm ${value.trim() === '' || valid ? '' : '!border-red-500'}`}
          />
          <span className="text-[13px] text-slate-500">MB</span>
        </div>
      </Dialog>
    </Action>
  );
}

/**
 * Per-lambda daily query allowance for the built-in `agent` capability,
 * overriding the tier default (0 = disallowed, null = inherit tier).
 */
export function AgentAllowanceAction({ token, detail, onChanged, deny }: {
  token: string;
  detail: AdminLambdaDetail;
  onChanged: (detail: AdminLambdaDetail) => void;
  deny: () => void;
}) {
  const toast = useToast();

  const [open, setOpen] = useState(false);
  const [value, setValue] = useState('');
  const [busy, setBusy] = useState(false);

  const { lambda } = detail;
  const tier = lambda.tierPolicy.agentQueriesPerDay ?? null;
  const own = lambda.agentQueriesPerDay ?? null;

  useEffect(() => {
    if (open) {
      setValue(own != null ? String(own) : '');
    }
  }, [open, own]);

  const parsed = Number(value.trim());
  const valid = value.trim() !== '' && Number.isFinite(parsed) && Number.isInteger(parsed) && parsed >= 0 && parsed <= 1_000_000;

  async function save(queriesPerDay: number | null) {
    setBusy(true);

    try {
      onChanged(await api.admin.changeAgentLimit(token, lambda.publicKey, queriesPerDay));
      setOpen(false);
      toast(queriesPerDay == null ? `“${lambda.publicKey}” uses its tier’s agent quota again.` : `Changed the daily agent quota of “${lambda.publicKey}”.`, 'success');
    } catch (error) {
      if (refusedToken(error) && !(error as ApiError).kind) {
        deny();
      } else {
        toast(error instanceof ApiError ? error.message : 'Could not change the daily agent quota.', 'error');
      }
    } finally {
      setBusy(false);
    }
  }

  const demo = isDemo(lambda.tier);
  const showQuota = (limit: number | null) => (limit == null ? 'Unlimited' : `${limit} / day`);

  return (
    <Action
      label="Agent quota"
      state={own != null
        ? <>{showQuota(own)} <span className="text-slate-500">(its own; tier {showQuota(tier).toLowerCase()})</span></>
        : <>{showQuota(tier)} <span className="text-slate-500">(its tier’s)</span></>}
      note={demo ? 'Demo tiers are managed automatically.' : undefined}
    >
      {!demo && (
        <button type="button" onClick={() => setOpen(true)} className={`btn-ghost ${actionButton}`}>
          Change…
        </button>
      )}

      <Dialog
        title={`Agent quota of “${lambda.publicKey}”`}
        open={open}
        onClose={() => setOpen(false)}
        footer={
          <>
            {own != null && (
              <button type="button" onClick={() => save(null)} disabled={busy} className="btn-ghost mr-auto">
                Use tier’s
              </button>
            )}
            <button type="button" onClick={() => setOpen(false)} className="btn-ghost">Cancel</button>
            <button type="button" onClick={() => save(parsed)} disabled={busy || !valid} className="btn-primary">
              {busy && <IconSpinner />}
              Save
            </button>
          </>
        }
      >
        <p className="text-sm text-slate-600 dark:text-slate-400">
          Daily UTC query allowance for this lambda’s built-in agent capability, in place of its tier’s {showQuota(tier).toLowerCase()}.
          Enter 0 to disallow queries, or clear to inherit the tier’s limit. Tier defaults are under{' '}
          <Link to="/admin/limits" className="text-accent-600 hover:underline dark:text-accent-400">Limits</Link>.
        </p>
        <label className="mt-4 block text-[13px] font-medium" htmlFor="agent-allowance">Queries per day</label>
        <div className="mt-1 flex items-center gap-2">
          <input
            id="agent-allowance"
            inputMode="numeric"
            value={value}
            onChange={(event) => setValue(event.target.value)}
            placeholder={tier == null ? 'Unlimited' : String(tier)}
            className={`field w-32 text-sm ${value.trim() === '' || valid ? '' : '!border-red-500'}`}
          />
          <span className="text-[13px] text-slate-500">/ day</span>
        </div>
      </Dialog>
    </Action>
  );
}
