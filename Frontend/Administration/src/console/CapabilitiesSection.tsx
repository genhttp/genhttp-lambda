import { useCallback, useEffect, useState } from 'react';
import { Link } from 'react-router-dom';

import { ApiError, api, refusedToken, type AdminCapability, type CapabilityRule } from '@genhttp-lambda/kit/api';
import { IconSpinner } from '@genhttp-lambda/kit/components/Icons';
import { useToast } from '@genhttp-lambda/kit/components/Toast';
import { Section } from '@genhttp-lambda/kit/ui/ui';
import { CapabilityIcon, Chip } from './capabilities';
import type { Access } from './context';
import { Reading, count } from './parts';

/** The tiers in the order the panel has them everywhere. */
const TIERS = ['Sandbox', 'Production', 'System', 'Demo'];

const RULES: { rule: CapabilityRule; label: string; title: string }[] = [
  { rule: 'Allow', label: 'Allow', title: 'Every lambda of the tier may use it, unless you decided otherwise for one' },
  { rule: 'Ask', label: 'Ask', title: 'Owners ask for it, saying what for, and you decide under Requests' },
  { rule: 'Deny', label: 'Deny', title: 'No lambda of the tier may use it, unless you decided otherwise for one' },
];

/**
 * What lambdas may use beyond their code - a database, files, secrets,
 * connecting to other servers, and whatever the installation's host adds -
 * and what each tier allows of it: allowed, asked for, or denied.
 *
 * A row of tiers per capability, each with its three rules, and how many
 * lambdas have it, ask for it or keep data of it. Ask is offered only on
 * the tiers whose lambdas have an owner who could ask: the demos and the
 * installation's own have none. A rule decides only where the operator
 * did not decide for a lambda, which comes first either way.
 *
 * Taking a rule away never deletes anything: a lambda keeps what it
 * stored, and its code stops compiling where it uses what it may no longer.
 * The room the data takes is one allowance per tier, under Limits, shared
 * by every capability that keeps data.
 */
export function CapabilitiesSection({ access }: { access: Access }) {
  const { token, deny, changed } = access;

  const [capabilities, setCapabilities] = useState<AdminCapability[] | null>(null);
  const [failure, setFailure] = useState<string | null>(null);

  const load = useCallback(async () => {
    try {
      setCapabilities(await api.admin.capabilities(token));
      setFailure(null);
    } catch (error) {
      if (refusedToken(error)) {
        deny();
      } else {
        setFailure('Could not load capabilities.');
      }
    }
  }, [token, deny]);

  useEffect(() => {
    load();
  }, [load]);

  return (
    <Section
      title="Capabilities"
      hint="What lambdas may use beyond their code, and what each tier allows of it. A decision you make for one lambda comes before its tier’s rule. Taking a capability away never deletes data."
    >
      {capabilities === null ? (
        <Reading what="capabilities" failure={failure} />
      ) : (
        <div className="space-y-4">
          {capabilities.map((capability) => (
            <Capability
              key={capability.id}
              capability={capability}
              token={token}
              deny={deny}
              onSaved={(saved) => {
                setCapabilities((all) => all?.map((c) => (c.id === saved.id ? saved : c)) ?? null);
                changed?.();
              }}
            />
          ))}

          <p className="text-xs text-slate-500">
            The room data takes is one allowance per tier, shared by every capability that keeps data: set it under{' '}
            <Link to="/admin/limits" className="text-accent-600 hover:underline dark:text-accent-400">Limits</Link>, or give a lambda its own on its page.
          </p>
        </div>
      )}
    </Section>
  );
}

function Capability({ capability, token, deny, onSaved }: {
  capability: AdminCapability;
  token: string;
  deny: () => void;
  onSaved: (saved: AdminCapability) => void;
}) {
  const toast = useToast();

  const [rules, setRules] = useState<Record<string, CapabilityRule>>(capability.rules);
  const [saving, setSaving] = useState(false);

  useEffect(() => {
    setRules(capability.rules);
  }, [capability.rules]);

  const edited = TIERS.some((tier) => rules[tier] !== capability.rules[tier]);
  const counted = capability.counted;

  async function save() {
    setSaving(true);

    try {
      // only what changed, so a rule somebody else saved meanwhile is left alone
      const changes = Object.fromEntries(TIERS.filter((tier) => rules[tier] !== capability.rules[tier]).map((tier) => [tier, rules[tier]]));

      onSaved(await api.admin.saveCapabilityRules(token, capability.id, changes));
      toast(`Saved the rules of ${capability.name}.`, 'success');
    } catch (error) {
      if (refusedToken(error) && !(error as ApiError).kind) {
        deny();
      } else {
        toast(error instanceof ApiError ? error.message : 'Could not save rules.', 'error');
      }
    } finally {
      setSaving(false);
    }
  }

  return (
    <section className="surface" aria-label={capability.name}>
      <header className="flex flex-wrap items-start gap-x-3 gap-y-2 border-b border-grey-300 px-4 py-3 dark:border-ink-800">
        <span className="mt-0.5 flex h-8 w-8 shrink-0 items-center justify-center rounded-full bg-slate-400/10 text-slate-600 dark:text-slate-300">
          <CapabilityIcon id={capability.id} />
        </span>
        <div className="min-w-0 flex-1">
          <h2 className="flex flex-wrap items-center gap-2 text-sm font-medium">
            {capability.name}
            <code className="font-mono text-[11px] font-normal text-slate-500">{capability.id}</code>
            {!capability.builtIn && <Chip tone="bg-accent-500/10 text-accent-700 dark:text-accent-400" title="Added by this installation's host">custom</Chip>}
            {capability.stateful && <Chip tone="bg-slate-400/10 text-slate-600 dark:text-slate-300" title="Keeps data, which its owner switches on and off">keeps data</Chip>}
            {!capability.offered && <Chip tone="bg-slate-400/10 text-slate-500" title="No tier allows it or lets owners ask: agents are not told about it">disabled</Chip>}
          </h2>
          <p className="mt-0.5 text-[13px] text-slate-600 dark:text-slate-400">{capability.summary}</p>
          {capability.chooses && (
            <p className="mt-1 text-[12px] text-slate-500">Where it is allowed, a lambda’s code chooses {capability.chooses}, whatever its request says.</p>
          )}
        </div>
      </header>

      <div className="grid gap-px bg-grey-300 dark:bg-ink-800 sm:grid-cols-2 xl:grid-cols-4">
        {TIERS.map((tier) => (
          <div key={tier} className="bg-white px-4 py-3 dark:bg-ink-900">
            <p className="flex items-center gap-1.5 text-xs text-slate-500">
              {tier}
              {rules[tier] !== capability.rules[tier] && <span className="h-1.5 w-1.5 rounded-full bg-amber-500" title="Changed, not saved yet" />}
            </p>
            <div role="radiogroup" aria-label={`${capability.name} in ${tier}`} className="mt-1.5 inline-flex rounded-md border border-grey-300 p-0.5 dark:border-ink-700">
              {RULES.map(({ rule, label, title }) => {
                const askable = rule !== 'Ask' || capability.askable.includes(tier);
                const chosen = rules[tier] === rule;

                return (
                  <button
                    key={rule}
                    type="button"
                    role="radio"
                    aria-checked={chosen}
                    disabled={!askable || saving}
                    title={askable ? title : 'Lambdas of this tier have no owner who could ask'}
                    onClick={() => setRules((current) => ({ ...current, [tier]: rule }))}
                    className={`rounded px-2.5 py-1 text-[12px] font-medium transition-colors disabled:cursor-not-allowed disabled:opacity-40 ${
                      chosen
                        ? rule === 'Allow'
                          ? 'bg-emerald-500/15 text-emerald-700 dark:text-emerald-400'
                          : rule === 'Ask'
                            ? 'bg-amber-500/15 text-amber-700 dark:text-amber-400'
                            : 'bg-slate-400/20 text-slate-700 dark:text-slate-200'
                        : 'text-slate-500 hover:text-ink-900 dark:hover:text-slate-100'
                    }`}
                  >
                    {label}
                  </button>
                );
              })}
            </div>
          </div>
        ))}
      </div>

      <footer className="flex flex-wrap items-center gap-x-4 gap-y-2 border-t border-grey-300 px-4 py-2.5 text-[12px] text-slate-500 dark:border-ink-800">
        {counted ? (
          <span className="flex flex-wrap gap-x-3 gap-y-1">
            <span>{count(counted.granted)} may use it</span>
            {capability.stateful && <span>{count(counted.active)} switched on</span>}
            {counted.pending > 0 ? (
              <Link to={`/admin/requests?capability=${encodeURIComponent(capability.id)}`} className="font-medium text-amber-700 hover:underline dark:text-amber-400">
                {count(counted.pending)} waiting
              </Link>
            ) : (
              <span>none waiting</span>
            )}
            {counted.declined > 0 && <span>{count(counted.declined)} declined</span>}
            {counted.kept > 0 && <span title="Data stays when a capability is taken away, until the owner deletes it">{count(counted.kept)} keep data without it</span>}
          </span>
        ) : (
          <span>Not counted yet</span>
        )}
        {!capability.saved && <span className="text-slate-400 dark:text-slate-600" title="As the platform or this installation's host set them">default rules</span>}

        {edited && (
          <span className="ml-auto flex gap-1.5">
            <button type="button" onClick={() => setRules(capability.rules)} disabled={saving} className="btn-ghost !px-3 !py-1 text-[12px]">Reset</button>
            <button type="button" onClick={save} disabled={saving} className="btn-primary !px-3 !py-1 text-[12px]">
              {saving && <IconSpinner className="h-3.5 w-3.5" />}
              Save
            </button>
          </span>
        )}
      </footer>
    </section>
  );
}
