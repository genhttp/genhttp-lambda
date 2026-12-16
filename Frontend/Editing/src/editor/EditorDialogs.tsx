import { useEffect, useState } from 'react';

import { aroundKey } from '@genhttp-lambda/kit/address';
import {
  ApiError,
  CAPABILITY_REFUSED,
  api,
  isActive,
  type Feature,
  type FeatureMerge,
  type Lambda,
  type LambdaCapability,
  type LambdaFile,
} from '@genhttp-lambda/kit/api';
import { Dialog } from '@genhttp-lambda/kit/components/Dialog';
import { IconSpark, IconSpinner } from '@genhttp-lambda/kit/components/Icons';
import { Diagnostics } from '../components/Diagnostics';
import { AskDialog } from '../control/capabilities/AskDialog';
import { askable } from '../control/capabilities/words';
import { useControl, type Rejection } from '../control/context';
import { BaseDialog, DeleteFeatureDialog, MergeDialog, NewFeatureDialog, NotesDialog } from '../control/FeatureDialogs';
import { useEditorT } from '../i18n';
import type { FeatureDialogKind } from './useEditorActions';

/**
 * All editor-level dialogs: deployment/preview rejection diagnostics,
 * asking for a capability, feature creation/merge/notes/rebase/delete, lambda
 * rename, and permanent lambda deletion.
 */
export function EditorDialogs({
  base,
  lambdaUrl,
  open,
  rejection,
  onCloseRejection,
  askingFor,
  onAskFor,
  creating,
  onCloseCreating,
  onFeatureCreated,
  merging,
  onCloseMerging,
  onFeatureMerged,
  featureDialog,
  onFeatureDialog,
  onFeatureDeleted,
  renaming,
  onCloseRenaming,
  onRenamed,
  removing,
  onCloseRemoving,
  onRemoveLambda,
  onGo,
}: {
  base: string;
  lambdaUrl: string | null;
  open: Feature | null | undefined;
  rejection: Rejection | null;
  onCloseRejection: () => void;
  askingFor: LambdaCapability | null;
  onAskFor: (capability: LambdaCapability | null) => void;
  creating: { base?: number; files?: LambdaFile[] } | null;
  onCloseCreating: () => void;
  onFeatureCreated: (feature: Feature, carried: boolean) => void;
  merging: string | null;
  onCloseMerging: () => void;
  onFeatureMerged: (result: FeatureMerge) => void;
  featureDialog: FeatureDialogKind;
  onFeatureDialog: (dialog: FeatureDialogKind) => void;
  onFeatureDeleted: (name: string) => void;
  renaming: boolean;
  onCloseRenaming: () => void;
  onRenamed: (updated: Lambda) => void;
  removing: boolean;
  onCloseRemoving: () => void;
  onRemoveLambda: () => Promise<void>;
  onGo: (to: string) => boolean;
}) {
  const control = useControl();
  const { privateKey, lambda, features, agent, simple, summary } = control;
  const t = useEditorT();
  const said = t.frame;

  const changing = isActive(agent.state?.job);

  // the feature being put online, as last read - gone when it was merged or deleted meanwhile
  const putting = merging ? (features.find((f) => f.key === merging) ?? null) : null;

  // a deployment or a preview refused for using what the lambda may not use -
  // said as such, with the way to ask for it
  const capabilityRefused = rejection?.diagnostics.some((d) => CAPABILITY_REFUSED.includes(d.id)) === true;

  // what the code uses that can be asked for now, the simple view asks for at
  // once; the full view opens the capabilities, which say what each is
  const askFor = (summary?.capabilities ?? []).find((c) => c.uses && askable(c)) ?? null;

  return (
    <>
      <Dialog
        title={capabilityRefused
          ? (simple ? t.capabilities.simple.refused : t.capabilities.refused)
          : rejection?.feature ? t.features.previewRejected : simple ? t.simple.refused : rejection?.version != null ? said.rejected(rejection.version) : said.refused}
        open={rejection !== null}
        onClose={onCloseRejection}
        footer={
          <>
            {/* refused for using what it may not: asking is the way on, not the code */}
            {capabilityRefused && (
              <button
                type="button"
                className="btn-ghost"
                onClick={() => {
                  onCloseRejection();

                  if (simple && askFor) {
                    onAskFor(askFor);
                  } else {
                    onGo(`${base}/capabilities`);
                  }
                }}
              >
                {simple ? (askFor ? t.capabilities.simple.ask : t.capabilities.simple.openCapabilities) : t.capabilities.openCapabilities}
              </button>
            )}
            {/* in the simple view, what is wrong with the code is the agent's to fix, not the owner's to read */}
            {simple && agent.state?.available && !changing && (
              <button
                type="button"
                className="btn-ghost"
                onClick={() => {
                  const feature = rejection?.feature;

                  onCloseRejection();
                  control.askAgent(feature, feature ? undefined : t.simple.fixRefused);
                }}
              >
                <IconSpark className="h-4 w-4" />
                {t.simple.fix}
              </button>
            )}
            {!simple && (rejection?.version != null || rejection?.feature) && (
              <button
                type="button"
                className="btn-ghost"
                onClick={() => {
                  const { version, feature } = rejection;
                  onCloseRejection();

                  if (feature) {
                    control.openFeature(feature, 'code');
                  } else {
                    control.edit(version);
                  }
                }}
              >
                {said.openCode}
              </button>
            )}
            <button type="button" onClick={onCloseRejection} className="btn-primary">
              {said.close}
            </button>
          </>
        }
      >
        <p className="text-slate-600 dark:text-slate-400">
          {capabilityRefused
            ? (simple ? t.capabilities.simple.refusedText : t.capabilities.refusedText)
            : simple ? t.simple.refusedText : rejection?.feature ? t.features.previewNotCompiling : said.notCompiling}
        </p>
        {!simple && (
          <div className="max-h-72 overflow-y-auto border border-slate-200 dark:border-ink-800">
            <Diagnostics diagnostics={rejection?.diagnostics ?? []} state="idle" onSelect={() => undefined} />
          </div>
        )}
      </Dialog>

      <AskDialog capability={askingFor} open={askingFor !== null} onClose={() => onAskFor(null)} />

      <NewFeatureDialog
        open={creating !== null}
        base={creating?.base}
        files={creating?.files}
        onClose={onCloseCreating}
        onCreated={(feature) => onFeatureCreated(feature, creating?.files != null)}
      />

      {putting && (
        <MergeDialog
          feature={putting}
          open={merging !== null}
          onClose={onCloseMerging}
          onMerged={onFeatureMerged}
          onRebase={() => {
            onCloseMerging();

            // marked from the feature's own page, where the dialog for it is
            if (putting.key === open?.key) {
              onFeatureDialog('base');
            } else {
              control.openFeature(putting.key);
            }
          }}
        />
      )}

      {open && (
        <>
          <NotesDialog feature={open} open={featureDialog === 'notes'} onClose={() => onFeatureDialog(null)} />
          <BaseDialog feature={open} open={featureDialog === 'base'} onClose={() => onFeatureDialog(null)} />
          <DeleteFeatureDialog
            feature={open}
            open={featureDialog === 'delete'}
            onClose={() => onFeatureDialog(null)}
            onDeleted={() => onFeatureDeleted(open.name)}
          />
        </>
      )}

      <RenameDialog
        open={renaming}
        current={lambda.publicKey}
        template={lambdaUrl}
        onClose={onCloseRenaming}
        onRenamed={onRenamed}
        privateKey={privateKey}
      />

      <Dialog
        title={simple ? t.simple.deleteTitle : said.deleteTitle}
        open={removing}
        onClose={onCloseRemoving}
        footer={
          <>
            <button type="button" onClick={onCloseRemoving} className="btn-ghost">
              {said.cancel}
            </button>
            <button type="button" className="btn-danger" onClick={onRemoveLambda}>
              {said.deleteForGood}
            </button>
          </>
        }
      >
        <p className="text-slate-600 dark:text-slate-400">
          {said.deleteText(<code className="font-mono">{lambda.publicKey}</code>)}
        </p>
      </Dialog>
    </>
  );
}

function RenameDialog({
  open,
  current,
  template,
  privateKey,
  onClose,
  onRenamed,
}: {
  open: boolean;
  current: string;
  /** Where a lambda answers, with {key} where its key goes - nothing until the server said. */
  template: string | null;
  privateKey: string;
  onClose: () => void;
  onRenamed: (lambda: Lambda) => void;
}) {
  const said = useEditorT().frame;
  const { before, after } = aroundKey(template ?? '');
  const [value, setValue] = useState(current);
  const [error, setError] = useState<string | null>(null);
  const [working, setWorking] = useState(false);

  useEffect(() => {
    if (open) {
      setValue(current);
      setError(null);
    }
  }, [open, current]);

  async function submit() {
    const normalized = value.trim().toLowerCase();

    if (normalized.length < 3 || normalized.length > 40) {
      setError(said.renameLength);
      return;
    }

    if (!/^[a-z0-9-]+$/.test(normalized)) {
      setError(said.renameChars);
      return;
    }

    if (normalized.startsWith('-') || normalized.endsWith('-')) {
      setError(said.renameDash);
      return;
    }

    setWorking(true);
    setError(null);

    try {
      onRenamed(await api.changeKey(privateKey, normalized));
    } catch (caught) {
      setError(caught instanceof ApiError ? caught.message : said.renameFailed);
    } finally {
      setWorking(false);
    }
  }

  return (
    <Dialog
      title={said.rename}
      open={open}
      onClose={onClose}
      footer={
        <>
          <button type="button" onClick={onClose} className="btn-ghost">
            {said.cancel}
          </button>
          <button type="button" onClick={submit} disabled={working} className="btn-primary">
            {working && <IconSpinner />}
            {said.moveIt}
          </button>
        </>
      }
    >
      <p className="text-slate-600 dark:text-slate-400">{said.renameText}</p>

      {/* the key is the first part of the address, so it is typed where it goes */}
      <div className="flex items-center gap-2">
        {before && <span className="shrink-0 font-mono text-sm text-slate-500">{before}</span>}
        <input
          autoFocus
          value={value}
          onChange={(event) => setValue(event.target.value)}
          onKeyDown={(event) => event.key === 'Enter' && submit()}
          spellCheck={false}
          autoComplete="off"
          className="field min-w-0 font-mono"
        />
        {after && <span className="shrink-0 font-mono text-sm text-slate-500">{after}</span>}
      </div>

      {error && <p className="text-xs text-red-500">{error}</p>}
    </Dialog>
  );
}
