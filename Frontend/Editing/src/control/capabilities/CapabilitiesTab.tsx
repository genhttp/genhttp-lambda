import { useCallback, useEffect, useMemo, useState } from 'react';

import { ApiError, api, isDemo, type LambdaCapability } from '@genhttp-lambda/kit/api';
import { useToast } from '@genhttp-lambda/kit/components/Toast';
import { Loading } from '@genhttp-lambda/kit/ui/Loading';
import { Section } from '@genhttp-lambda/kit/ui/ui';
import { useEditorT } from '../../i18n';
import { useControl } from '../context';
import { AskDialog } from './AskDialog';
import { CapabilityRow, GiveUpDialog, SwitchOffDialog } from './CapabilityRow';
import { SimpleCapabilities } from './SimpleCapabilities';

/**
 * What the lambda may use beyond its code - its capabilities - and the one
 * thing to do about each: the overview that is the control, where the
 * sections of the data kinds are only their content.
 *
 * The full view lists every capability the site offers, the platform's own
 * first: where it stands and why, whether the code uses it, how full one
 * that stores data is - and the single action that fits, a switch for one
 * that stores data, a request for one the site operator decides. Connecting
 * to other servers, and what a site adds, have no section of their own: they
 * are here only.
 *
 * The simple view says the same in plain words - what the app can do, and
 * what it needs permission for - with no switches and nothing about code:
 * the agent switches on what the app needs, and the owner asks for what the
 * operator decides.
 */
export function CapabilitiesTab() {
  const control = useControl();
  const t = useEditorT();
  const said = t.capabilities;
  const toast = useToast();

  const { privateKey, simple, summary } = control;

  const readOnly = isDemo(control.lambda.tier) || control.lambda.blocked != null;

  const [list, setList] = useState<LambdaCapability[] | null>(null);
  const [failure, setFailure] = useState<string | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [asking, setAsking] = useState<LambdaCapability | null>(null);
  const [switchingOff, setSwitchingOff] = useState<LambdaCapability | null>(null);
  const [givingUp, setGivingUp] = useState<LambdaCapability | null>(null);

  const read = useCallback(async () => {
    try {
      setList(await api.lambdaCapabilities(privateKey));
      setFailure(null);
    } catch (error) {
      setFailure(error instanceof ApiError ? error.message : said.readFailed);
    }
  }, [privateKey, said]);

  /*
   * What each holds is measured where the list is read, so it is read again
   * when where they stand changes - the agent switched one on, the operator
   * decided - not every time the summary's figures come in.
   */
  const standing = useMemo(
    () => (summary?.capabilities ?? []).map((c) => `${c.id}:${c.state}:${c.on}:${c.status}:${c.uses}`).join(','),
    [summary],
  );

  useEffect(() => {
    read();
  }, [read, standing]);

  /** Does something to one capability, then reads it and the lambda again. */
  async function act(id: string, action: () => Promise<unknown>, done: string) {
    setBusy(id);

    try {
      await action();
      await Promise.all([read(), control.refresh()]);
      toast(done, 'success');
    } catch (error) {
      toast(error instanceof ApiError ? error.message : said.failed, 'error');
    } finally {
      setBusy(null);
    }
  }

  const title = simple ? said.simple.title : t.frame.sections.capabilities;

  return (
    <Section title={title} hint={simple ? undefined : said.hint}>
      {failure && <p className="mb-6 text-sm text-red-500">{failure}</p>}

      {readOnly && (
        <p className="-mt-1 mb-4 text-[13px] text-slate-500">{control.lambda.blocked != null ? said.blocked : said.demo}</p>
      )}

      {list === null && !failure ? (
        <Loading>{said.loading}</Loading>
      ) : list === null ? null : simple ? (
        <SimpleCapabilities
          list={list}
          readOnly={readOnly}
          busy={busy}
          onAsk={setAsking}
          onTakeBack={(c) => act(c.id, () => api.withdrawCapability(privateKey, c.id), said.simple.taken)}
        />
      ) : (
        <ul className="space-y-3">
          {list.map((capability) => (
            <CapabilityRow
              key={capability.id}
              capability={capability}
              readOnly={readOnly}
              busy={busy === capability.id}
              onSwitchOn={(name) => act(capability.id, () => api.enableCapability(privateKey, capability.id), said.switchedOn(name))}
              onSwitchOff={() => setSwitchingOff(capability)}
              onAsk={() => setAsking(capability)}
              onWithdraw={() => act(capability.id, () => api.withdrawCapability(privateKey, capability.id), said.withdrawn)}
              onGiveUp={() => setGivingUp(capability)}
            />
          ))}
        </ul>
      )}

      <AskDialog capability={asking} open={asking !== null} onClose={() => setAsking(null)} onAsked={() => read()} />

      <SwitchOffDialog
        capability={switchingOff}
        online={control.lambda.activeVersion != null}
        onClose={() => setSwitchingOff(null)}
        onConfirm={(c, name) => {
          setSwitchingOff(null);
          void act(c.id, () => api.disableCapability(privateKey, c.id), said.switchedOff(name));
        }}
      />

      <GiveUpDialog
        capability={givingUp}
        onClose={() => setGivingUp(null)}
        onConfirm={(c, name) => {
          setGivingUp(null);
          void act(c.id, () => api.withdrawCapability(privateKey, c.id), said.givenUp(name));
        }}
      />
    </Section>
  );
}
