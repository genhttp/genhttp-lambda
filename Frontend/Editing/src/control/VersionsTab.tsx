import { useEffect, useRef, useState } from 'react';
import { useSearchParams } from 'react-router-dom';

import { ApiError, api, isDemo, type LambdaFile, type VersionContent, type VersionInfo } from '@genhttp-lambda/kit/api';
import { IconChevronDown } from '@genhttp-lambda/kit/components/Icons';
import { useEditorT } from '../i18n';
import { ChangeList } from './Changes';
import { Compare } from './Compare';
import { useControl, type Control } from './context';
import { AgentMark, Ago, Empty, Quote, Section } from '@genhttp-lambda/kit/ui/ui';
import { Loading } from '@genhttp-lambda/kit/ui/Loading';

/**
 * Every version, newest first: what it changed in a line, and - opened - what
 * was asked for and which files it changed.
 *
 * What the lines of those files are is the comparison's (Compare.tsx), which
 * shows any two versions side by side rather than a version against the one
 * before it in a row of the list: ?compare= names the newer side, ?from= the
 * older - the one before it where none is named - and ?file= the file to
 * show. A link can name the version to open instead, with ?version=.
 *
 * Versions never change once saved, so each opened one offers to start a
 * feature from it: that is where a change is worked on, and a feature
 * becomes the next version once it is merged.
 */
export function VersionsTab() {
  const control = useControl();
  const t = useEditorT();
  const { versions, lambda } = control;
  const [params, setParams] = useSearchParams();
  const asked = Number(params.get('version')) || null;
  const [open, setOpen] = useState<number | null>(asked);

  // a link followed while the section is already open still opens its version
  useEffect(() => {
    if (asked != null) {
      setOpen(asked);
    }
  }, [asked]);

  const to = Number(params.get('compare')) || null;
  const before = to != null ? versions[versions.findIndex((v) => v.version === to) + 1]?.version : undefined;
  const from = Number(params.get('from')) || before || to;

  const comparing = (next: { from: number; to: number; file?: string | null }) => {
    const query = new URLSearchParams({ compare: String(next.to), from: String(next.from) });

    if (next.file) {
      query.set('file', next.file);
    }

    setParams(query, { replace: true });
  };

  return (
    <Section title={t.frame.sections.versions} hint={t.versions.hint(control.summary?.limits.versions ?? 50)}>
      {to != null && from != null && versions.length > 0 ? (
        <Compare
          from={from}
          to={to}
          file={params.get('file')}
          onPick={comparing}
          onBack={() => {
            setOpen(to);
            setParams({ version: String(to) }, { replace: true });
          }}
        />
      ) : versions.length === 0 ? (
        <Empty>{t.versions.none}</Empty>
      ) : (
        <ol className="divide-y divide-slate-200 border-y border-slate-200 dark:divide-ink-800 dark:border-ink-800">
          {versions.map((version, index) => (
            <Row
              key={version.version}
              control={control}
              version={version}
              previous={versions[index + 1]}
              live={version.version === lambda.activeVersion}
              latest={index === 0}
              open={open === version.version}
              onToggle={() => setOpen((was) => (was === version.version ? null : version.version))}
              reveal={asked === version.version}
              onCompare={(file) => comparing({ from: versions[index + 1]?.version ?? version.version, to: version.version, file })}
            />
          ))}
        </ol>
      )}
    </Section>
  );
}

function Row({
  control,
  version,
  previous,
  live,
  latest,
  open,
  onToggle,
  reveal,
  onCompare,
}: {
  control: Control;
  version: VersionInfo;
  previous?: VersionInfo;
  live: boolean;
  latest: boolean;
  open: boolean;
  onToggle: () => void;
  /** Whether the address asked for this version, so it is scrolled to. */
  reveal: boolean;
  /** Opens the comparison of this version with the one before, at a file where one is named. */
  onCompare: (file?: string) => void;
}) {
  const said = useEditorT().versions;
  const row = useRef<HTMLLIElement>(null);

  useEffect(() => {
    if (reveal) {
      row.current?.scrollIntoView({ block: 'start', behavior: 'smooth' });
    }
  }, [reveal]);

  return (
    <li ref={row} className="scroll-mt-4">
      <div className="group flex items-center gap-3 py-3">
        <button type="button" onClick={onToggle} className="flex min-w-0 flex-1 items-center gap-3 text-left" aria-expanded={open}>
          <IconChevronDown className={`h-4 w-4 shrink-0 text-slate-400 transition-transform ${open ? '' : '-rotate-90'}`} />
          <span className="w-8 shrink-0 text-[13px] tabular-nums text-slate-500" title={said.versionLabel(version.version, false)}>{version.version}</span>
          <span className="min-w-0 flex-1 truncate text-[15px]" title={version.change ?? undefined}>
            {version.change ?? <span className="text-slate-400">{said.noDescription}</span>}
          </span>
        </button>

        <span className="flex shrink-0 items-center gap-3 text-[13px] text-slate-500">
          {live && (
            <span className="flex items-center gap-1.5 text-emerald-600 dark:text-emerald-400">
              <span className="h-1.5 w-1.5 rounded-full bg-emerald-500" />
              {said.online}
            </span>
          )}
          <AgentMark origin={version.origin} git written={version} detail />
          <Ago at={version.created} className="hidden w-24 text-right sm:inline" />
        </span>

        <span className="w-20 shrink-0 text-right">
          {!live && !isDemo(control.lambda.tier) && (
            <button
              type="button"
              onClick={() => control.deploy(version.version)}
              disabled={control.busy !== null}
              className="text-[13px] font-medium text-accent-500 opacity-70 hover:underline group-hover:opacity-100 disabled:opacity-40"
              title={latest ? said.putOnline : said.rollBackTitle}
            >
              {latest ? said.deploy : said.rollBack}
            </button>
          )}
        </span>
      </div>

      {open && <Detail control={control} version={version} previous={previous} onCompare={onCompare} />}
    </li>
  );
}

function Detail({ control, version, previous, onCompare }: {
  control: Control;
  version: VersionInfo;
  previous?: VersionInfo;
  onCompare: (file?: string) => void;
}) {
  const said = useEditorT().versions;
  const [sides, setSides] = useState<{ before: LambdaFile[]; after: LambdaFile[] } | null>(null);
  const [failure, setFailure] = useState<string | null>(null);

  useEffect(() => {
    let alive = true;

    Promise.all([
      api.version(control.privateKey, version.version),
      previous ? api.version(control.privateKey, previous.version).catch(() => null) : Promise.resolve(null as VersionContent | null),
    ])
      .then(([after, before]) => alive && setSides({ before: before?.files ?? [], after: after.files }))
      .catch((error) => alive && setFailure(error instanceof ApiError ? error.message : said.readFailed));

    return () => {
      alive = false;
    };
  }, [control.privateKey, version.version, previous, said]);

  return (
    <div className="space-y-4 pb-5 pl-7 sm:pl-[3.75rem]">
      {/* what was asked for, in the words of whoever asked - the overview names only the change */}
      {version.specification && (
        <div>
          <p className="mb-1.5 text-xs font-medium uppercase tracking-wide text-slate-400">{said.asked}</p>
          <Quote>{version.specification}</Quote>
        </div>
      )}

      {/* which files it changed, named only: their lines are the comparison's */}
      {failure ? (
        <p className="text-sm text-red-500">{failure}</p>
      ) : sides === null ? (
        <Loading>{said.comparing}</Loading>
      ) : (
        <div className="max-w-3xl">
          <ChangeList before={sides.before} after={sides.after} theme={control.theme} empty={previous ? said.unchanged : said.first}
                      onOpen={previous ? (file) => onCompare(file) : undefined} folded={!previous} />
        </div>
      )}

      <div className="flex flex-wrap gap-4 text-[13px]">
        {previous && (
          <button type="button" onClick={() => onCompare()} className="text-accent-500 hover:underline">
            {said.compare(previous.version)}
          </button>
        )}
        {/* to read, or to change from - which saves a new version */}
        <button type="button" onClick={() => control.edit(version.version)} className="text-accent-500 hover:underline">
          {said.files}
        </button>
        <button type="button" onClick={() => control.openContext('docs', version.version)} className="text-accent-500 hover:underline">
          {said.docs}
        </button>
        {!isDemo(control.lambda.tier) && (
          <button type="button" onClick={() => control.startFeature(version.version)} className="text-accent-500 hover:underline"
                  title={said.featureTitle}>
            {said.feature}
          </button>
        )}
      </div>
    </div>
  );
}
