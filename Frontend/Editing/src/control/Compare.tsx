import { useEffect, useMemo, useState } from 'react';

import { ApiError, api, type LambdaFile } from '@genhttp-lambda/kit/api';
import { IconArrowLeft, IconChevronDown, IconSwap } from '@genhttp-lambda/kit/components/Icons';
import { Loading } from '@genhttp-lambda/kit/ui/Loading';
import { pill } from '@genhttp-lambda/kit/ui/ui';
import { useEditorT } from '../i18n';
import { ChangeList, Patch } from './Changes';
import { useControl } from './context';
import { compare } from './diff';
import { FileLayout, FilePane } from './FileBrowser';

/**
 * Two versions side by side, file by file: the files that differ on the
 * left, the lines of the one picked beside them - each side coloured by its
 * grammar, the way the code is.
 *
 * Any two versions, picked from the two fields at the top and swapped with
 * the button between them: the one before a change and the change, or what
 * is online and what an agent wrote since. For reading what changed, not for
 * changing it - there is the code for that, and the drafts - so it is a list
 * and the lines, and no more.
 */
export function Compare({ from, to, file, onPick, onBack }: {
  /** The older side, as a rule; any version. */
  from: number;
  to: number;
  /** The file whose lines are shown, where one was asked for. */
  file: string | null;
  onPick: (next: { from: number; to: number; file?: string | null }) => void;
  onBack: () => void;
}) {
  const control = useControl();
  const said = useEditorT().versions;
  const { versions, lambda } = control;

  const [sides, setSides] = useState<{ from: number; to: number; before: LambdaFile[]; after: LambdaFile[] } | null>(null);
  const [failure, setFailure] = useState<string | null>(null);

  useEffect(() => {
    let alive = true;

    setFailure(null);

    Promise.all([api.version(control.privateKey, from), api.version(control.privateKey, to)])
      .then(([before, after]) => alive && setSides({ from, to, before: before.files, after: after.files }))
      .catch((error) => alive && setFailure(error instanceof ApiError ? error.message : said.readFailed));

    return () => {
      alive = false;
    };
  }, [control.privateKey, from, to, said]);

  // what is shown is what was read for these two, never the two before them
  const current = sides != null && sides.from === from && sides.to === to ? sides : null;

  const changed = useMemo(() => (current ? compare(current.before, current.after).filter((d) => d.status !== 'same') : []), [current]);

  // the file asked for, or the first that changed - which is usually the one to read
  const shown = changed.find((d) => d.name === file) ?? changed[0] ?? null;

  const added = changed.reduce((sum, d) => sum + d.added, 0);
  const removed = changed.reduce((sum, d) => sum + d.removed, 0);

  const picker = (value: number, label: string, onChange: (version: number) => void) => (
    <label className={`${pill(false)} relative cursor-pointer pr-7`}>
      <span className="sr-only">{label}</span>
      <span>{said.versionLabel(value, value === lambda.activeVersion)}</span>
      <IconChevronDown className="pointer-events-none absolute right-2.5 h-3.5 w-3.5" />
      <select value={value} onChange={(event) => onChange(Number(event.target.value))} className="absolute inset-0 cursor-pointer opacity-0">
        {versions.map((v) => (
          <option key={v.version} value={v.version}>
            {v.version}
            {v.version === lambda.activeVersion ? ` (${said.online})` : ''}
            {v.change ? ` - ${v.change.slice(0, 60)}` : ''}
          </option>
        ))}
      </select>
    </label>
  );

  return (
    <div>
      <div className="mb-5 flex flex-wrap items-center gap-2">
        <button type="button" onClick={onBack} className="mr-2 inline-flex items-center gap-1.5 text-[13px] text-accent-500 hover:underline">
          <IconArrowLeft className="h-3.5 w-3.5" />
          {said.allVersions}
        </button>

        {picker(from, said.fromLabel, (version) => onPick({ from: version, to }))}
        <button
          type="button"
          onClick={() => onPick({ from: to, to: from, file: shown?.name })}
          className="rounded-full p-1.5 text-slate-400 hover:bg-accent-500/10 hover:text-accent-500"
          title={said.swap}
          aria-label={said.swap}
        >
          <IconSwap className="h-3.5 w-3.5" />
        </button>
        {picker(to, said.toLabel, (version) => onPick({ from, to: version }))}

        {current && changed.length > 0 && (
          <span className="text-[13px] text-slate-500 sm:ml-auto">
            {said.filesChanged(changed.length)}{' '}
            <span className="font-mono text-xs">
              <span className="text-emerald-600 dark:text-emerald-400">+{added}</span>{' '}
              <span className="text-red-500 dark:text-red-400">−{removed}</span>
            </span>
          </span>
        )}
      </div>

      {failure ? (
        <p className="text-sm text-red-500">{failure}</p>
      ) : current === null ? (
        <Loading className="py-10">{said.comparing}</Loading>
      ) : from === to ? (
        <p className="text-sm text-slate-500">{said.sameVersion}</p>
      ) : changed.length === 0 ? (
        <p className="text-sm text-slate-500">{said.noDifference}</p>
      ) : (
        <FileLayout
          label={said.changedFiles}
          nav={
            <ChangeList
              before={current.before}
              after={current.after}
              theme={control.theme}
              empty={said.noDifference}
              onOpen={(name) => onPick({ from, to, file: name })}
              selected={shown?.name ?? null}
            />
          }
        >
          {shown && (
            <FilePane
              grow
              name={shown.name}
              meta={
                shown.status !== 'changed' ? said.status[shown.status] : !shown.binary && (
                  <span className="font-mono">
                    <span className="text-emerald-600 dark:text-emerald-400">+{shown.added}</span>{' '}
                    <span className="text-red-500 dark:text-red-400">−{shown.removed}</span>
                  </span>
                )
              }
            >
              <Patch
                tall
                diff={shown}
                before={current.before.find((f) => f.name === shown.name)?.code ?? ''}
                after={current.after.find((f) => f.name === shown.name)?.code ?? ''}
                theme={control.theme}
              />
            </FilePane>
          )}
        </FileLayout>
      )}
    </div>
  );
}
