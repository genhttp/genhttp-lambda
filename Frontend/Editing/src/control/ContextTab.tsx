import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { useSearchParams } from 'react-router-dom';

import { ApiError, api, isActive, isDemo, type LambdaFile } from '@genhttp-lambda/kit/api';
import { CodeEditor } from '../components/CodeEditor';
import { Dialog } from '@genhttp-lambda/kit/components/Dialog';
import { IconAlert, IconBeaker, IconBook, IconChevronDown, IconCode, IconPencil, IconSpark, IconSpinner } from '@genhttp-lambda/kit/components/Icons';
import { Markdown } from '../components/Markdown';
import { useToast } from '@genhttp-lambda/kit/components/Toast';
import { useEditorT } from '../i18n';
import { ChangeList } from './Changes';
import { useControl } from './context';
import { DownloadButton, FileLayout, FilePane, PageToggle, Tree, Viewer, sizeOf, type PageView } from './FileBrowser';
import { download } from '@genhttp-lambda/kit/bytes';
import { bytes } from '@genhttp-lambda/kit/ui/format';
import { Loading } from '@genhttp-lambda/kit/ui/Loading';
import { Section, pill } from '@genhttp-lambda/kit/ui/ui';
import { useBeforeUnload } from './useBeforeUnload';
import { AREAS, DECISIONS, PRODUCT, TESTING, isPage, othersOf, pagesOf, within, type Area } from './written';

/** A page being written: which file, what it was when writing began, and what it is now. */
interface Writing {
  name: string;
  original: string;
  text: string;
}

/**
 * What a version says about itself, beside its program: its documentation,
 * or its tests - one component for both, because both are the same thing on
 * disk (a folder of its code, docs/ or tests/, with markdown pages and files
 * beside them) and should behave the same way on the screen.
 *
 * Written by agents, read here. In the full view they are browsed as the
 * code and the workspace are, a tree of the folder beside the file picked
 * (see FileBrowser.tsx), with its first page picked and rendered to be read:
 * the scripts and the test data are files like the pages, and a page every
 * version is meant to have and this one lacks is in the tree, struck
 * through. Each version has its own, so the version is picked like the
 * files of one, and a page says when that version changed it and can show
 * how. Opened on a draft, it is the draft's, compared with the version the
 * draft began from.
 *
 * Changing a page is possible in the full view, on the newest version or in
 * a draft, and changes that page and nothing else: a version never changes,
 * so the change is saved as the next version - with the same note every save
 * asks for, and put online with it when the newest version was online, so a
 * change of the documentation does not leave the app looking out of date.
 *
 * The simple view shows the documentation only, and of it only what the app
 * is and why - its product page - with a way to have the agent correct it
 * rather than a way to edit it: the owner says, the agent writes.
 */
export function ContextTab({ area, onDirty }: {
  area: Area;
  /** Says whether a page holds something unsaved, so leaving it can ask first. */
  onDirty: (dirty: boolean) => void;
}) {
  const control = useControl();
  const t = useEditorT();
  const said = t.context;
  const words = area === 'docs' ? said.docs : said.tests;
  const toast = useToast();
  const [params, setParams] = useSearchParams();

  const { lambda, versions, simple } = control;
  const feature = control.feature?.info ?? null;
  const featureKey = feature?.key ?? null;
  const featureRevision = feature?.revision ?? null;
  const demo = isDemo(lambda.tier);
  const { folder } = AREAS[area];

  // the newest, where agents work and a change of a page is saved
  const wanted = simple || feature ? lambda.latestVersion : Number(params.get('version')) || lambda.latestVersion || versions[0]?.version;
  const newest = feature != null || wanted === lambda.latestVersion;

  // what this version is compared with to say what it changed: the version
  // before it, or what a draft began from
  const index = versions.findIndex((v) => v.version === wanted);
  const previous = feature ? feature.base : index >= 0 ? versions[index + 1]?.version : undefined;

  const [files, setFiles] = useState<LambdaFile[] | null>(null);
  const [before, setBefore] = useState<LambdaFile[] | null>(null);
  const [failure, setFailure] = useState<string | null>(null);

  const [writing, setWriting] = useState<Writing | null>(null);
  const [writingShown, setWritingShown] = useState<'write' | 'preview'>('write');
  const [comparing, setComparing] = useState(false);

  const [asking, setAsking] = useState(false);
  const [note, setNote] = useState('');
  const [online, setOnline] = useState(true);
  const [clash, setClash] = useState<number | null>(null);
  const [busy, setBusy] = useState(false);

  const loadRequest = useRef(0);

  useEffect(() => () => {
    loadRequest.current += 1;
  }, []);

  const load = useCallback(async () => {
    const request = ++loadRequest.current;

    try {
      // its own folder only: the rest of the code may hold any number of files
      const [mine, theirs] = await Promise.all([
        featureKey
          ? api.feature.get(control.privateKey, featureKey, folder).then((content) => content.files)
          : wanted != null
            ? api.version(control.privateKey, wanted, folder).then((content) => content.files)
            : Promise.resolve([] as LambdaFile[]),
        previous != null
          ? api.version(control.privateKey, previous, folder).then((content) => content.files).catch(() => null)
          : Promise.resolve(null),
      ]);

      if (request !== loadRequest.current) {
        return;
      }

      setFiles(mine);
      setBefore(theirs);
      setFailure(null);
    } catch (error) {
      if (request !== loadRequest.current) {
        return;
      }

      setFailure(error instanceof ApiError ? error.message : said.readFailed);
    }
  }, [control.privateKey, featureKey, wanted, previous, folder, said]);

  const seenRevision = useRef<number | null>(featureRevision);

  useEffect(() => {
    setFiles(null);
    void load();
  }, [load]);

  useEffect(() => {
    if (featureRevision != null && featureRevision !== seenRevision.current && !writing) {
      seenRevision.current = featureRevision;
      void load();
    }
  }, [featureRevision, writing, load]);

  const dirty = writing != null && writing.text !== writing.original;

  useEffect(() => {
    onDirty(dirty);
  }, [dirty, onDirty]);

  useBeforeUnload(dirty);

  const all = files ?? [];

  /*
   * The pages there are, and the ones every version is meant to have even
   * where this one does not: a missing page is a pill of its own, which is
   * how it is noticed. The simple view has the product page only.
   */
  const slots = useMemo(() => {
    const pages = pagesOf(all, area);
    const expected = simple ? [PRODUCT] : AREAS[area].pages;

    const names = [...expected, ...pages.map((p) => p.name).filter((name) => !expected.includes(name) && !simple)];

    return names.map((name) => ({ name, file: pages.find((p) => p.name === name) ?? null }));
  }, [all, area, simple]);

  const others = simple ? [] : othersOf(all, area);

  // the file picked, within the folder - asked for as a page by a link from before the tree
  const chosen = params.get('file') ?? params.get('page');

  // the simple view reads its one page; the full view the file picked, or the first page
  const current = slots.find((slot) => slot.name === `${folder}${chosen}`) ?? slots[0];
  const asked = chosen != null ? `${folder}${chosen}` : null;
  const picked = !simple && asked != null && (all.some((f) => f.name === asked) || AREAS[area].pages.includes(asked)) ? asked : current.name;
  const pickedFile = all.find((f) => f.name === picked) ?? null;
  const pickedPage = pickedFile != null && isPage(pickedFile);

  const [shown, setShownPage] = useState<PageView>('preview');

  // the pages every version is meant to have, where this one has not
  const absent = useMemo(() => AREAS[area].pages.filter((name) => !all.some((f) => f.name === name)).map((name) => within(name, area)), [all, area]);
  const pinned = useMemo(() => AREAS[area].pages.map((name) => within(name, area)), [area]);
  const entries = useMemo(() => all.map((f) => ({ path: within(f.name, area), size: sizeOf(f) })), [all, area]);

  const agent = !demo && (control.agent.state?.available ?? false);
  const working = isActive(control.agent.state?.job);

  const editable = !simple && !demo;

  /** Goes somewhere else within the section, asking first when a page holds something unsaved. */
  function go(next: Record<string, string>) {
    if (dirty && !window.confirm(said.discard)) {
      return;
    }

    setWriting(null);
    setComparing(false);

    const query = new URLSearchParams();

    if (params.get('version') && !feature) {
      query.set('version', params.get('version')!);
    }

    Object.entries(next).forEach(([key, value]) => query.set(key, value));

    setParams(query, { replace: true });
  }

  function write(name: string, text: string) {
    setWriting({ name, original: text, text });
    setWritingShown('write');
  }

  function stop() {
    if (dirty && !window.confirm(said.discard)) {
      return;
    }

    setWriting(null);
  }

  /** Saves a page: into the draft at once, or - after the note - as the next version. */
  async function save() {
    if (!writing || !dirty) {
      return;
    }

    if (feature) {
      setBusy(true);

      try {
        await api.feature.change(control.privateKey, feature.key, { files: [{ name: writing.name, code: writing.text }] });

        toast(said.savedDraft, 'success');
        setWriting(null);

        await control.feature?.refresh();
        await load();
      } catch (error) {
        toast(error instanceof ApiError ? error.message : said.saveFailed, 'error');
      } finally {
        setBusy(false);
      }

      return;
    }

    // a version saved meanwhile is saved on top of; only a change of this very page is in the way
    setClash(null);

    if (lambda.latestVersion != null && wanted != null && lambda.latestVersion !== wanted) {
      try {
        const latest = await api.version(control.privateKey, lambda.latestVersion, folder);
        const theirs = latest.files.find((f) => f.name === writing.name)?.code ?? '';

        if (theirs !== writing.original) {
          setClash(lambda.latestVersion);
        }
      } catch {
        // said nothing about, and saved on top of all the same
      }
    }

    setNote('');
    setOnline(lambda.activeVersion != null && lambda.activeVersion === lambda.latestVersion);
    setAsking(true);
  }

  async function commit() {
    if (!writing) {
      return;
    }

    setAsking(false);
    setBusy(true);

    try {
      const deploy = online && lambda.activeVersion != null;

      const saved = await api.changeVersion(control.privateKey, {
        files: [{ name: writing.name, code: writing.text }],
        change: note.trim() || null,
      }, deploy);

      setWriting(null);

      await control.refresh();

      if (deploy && saved.deployment && !saved.deployment.success) {
        toast(said.savedNotOnline(saved.version), 'error');
      } else {
        toast(deploy ? said.savedOnline(saved.version) : said.savedVersion(saved.version), 'success');
      }

      go(chosen ? { file: chosen, version: String(saved.version) } : { version: String(saved.version) });
    } catch (error) {
      toast(error instanceof ApiError ? error.message : said.saveFailed, 'error');
    } finally {
      setBusy(false);
    }
  }

  const title = area === 'docs' ? (simple ? said.docs.titleSimple : said.docs.title) : said.tests.title;

  const changed = (name: string, file: LambdaFile | null) =>
    before != null && (before.find((f) => f.name === name)?.code ?? null) !== (file?.code ?? null);

  const empty = files != null && slots.every((slot) => !slot.file) && others.length === 0;

  return (
    <Section
      title={title}
      hint={simple ? said.docs.hintSimple : words.hint}
      actions={
        writing ? (
          <>
            <button type="button" onClick={stop} disabled={busy} className="btn-ghost !px-3 !py-1.5 text-[13px]">
              {said.cancel}
            </button>
            <button type="button" onClick={save} disabled={busy || !dirty} className="btn-primary !px-4 !py-1.5 text-[13px]" title="Ctrl+S">
              {busy && <IconSpinner />}
              {said.save}
            </button>
          </>
        ) : (
          editable && pickedPage && (
            <button
              type="button"
              onClick={() => write(pickedFile!.name, pickedFile!.code)}
              disabled={!newest}
              title={newest ? undefined : said.olderVersion}
              className="btn-ghost !px-3 !py-1.5 text-[13px]"
            >
              <IconPencil className="h-3.5 w-3.5" />
              {said.edit}
            </button>
          )
        )
      }
      pills={!simple && (
        <>
          {!feature && versions.length > 0 && wanted != null && (
            <label className={`${pill(false)} relative cursor-pointer pr-7`}>
              <span className="sr-only">{t.files.version}</span>
              <span>{t.files.shown(wanted, wanted === lambda.activeVersion, wanted === lambda.latestVersion)}</span>
              <IconChevronDown className="pointer-events-none absolute right-2.5 h-3.5 w-3.5" />
              <select
                value={wanted}
                onChange={(event) => go({ ...(chosen ? { file: chosen } : {}), version: event.target.value })}
                className="absolute inset-0 cursor-pointer opacity-0"
              >
                {versions.map((v) => (
                  <option key={v.version} value={v.version}>
                    {v.version}
                    {v.version === lambda.activeVersion ? t.files.optionOnline : ''}
                    {v.change ? ` - ${v.change.slice(0, 60)}` : ''}
                  </option>
                ))}
              </select>
            </label>
          )}
        </>
      )}
    >
      {feature && <p className="-mt-1 mb-4 max-w-2xl text-[13px] text-slate-600 dark:text-slate-400">{words.inDraft}</p>}

      {failure ? (
        <p className="text-sm text-red-500">{failure}</p>
      ) : files === null ? (
        <Loading className="py-10">{said.reading}</Loading>
      ) : writing ? (
        <Writer files={all} writing={writing} shown={writingShown} onShown={setWritingShown}
                onChange={(text) => setWriting({ ...writing, text })} onSave={save} />
      ) : empty ? (
        <Empty
          area={area}
          simple={simple}
          agent={agent && !working}
          editable={editable && newest}
          onAsk={() => control.askAgent(feature?.key, simple ? said.docs.describePrompt : words.writePrompt)}
          onWrite={() => write(area === 'docs' ? PRODUCT : TESTING, area === 'docs' ? said.skeleton.product : said.skeleton.testing)}
        />
      ) : simple ? (
        current.file ? (
          <article>
            <Markdown source={current.file.code} name={current.name} files={all} theme={control.theme} />
            {area === 'docs' && <Correction agent={agent && !working} onAsk={() => control.askAgent(undefined, said.docs.correctPrompt)} />}
          </article>
        ) : (
          <Missing name={current.name} agent={agent && !working} editable={false}
                   onAsk={() => control.askAgent(feature?.key, missingPrompt(current.name))} onWrite={() => undefined} />
        )
      ) : (
        <FileLayout
          label={said.files}
          nav={
            <Tree
              entries={entries}
              selected={within(picked, area)}
              onSelect={(path) => go({ file: path })}
              empty={said.noFiles}
              pinned={pinned}
              absent={absent}
              absentLabel={said.missingPill}
            />
          }
        >
          {pickedFile && pickedPage ? (
            <FilePane
              name={pickedFile.name}
              meta={bytes(sizeOf(pickedFile))}
              tools={
                <>
                  <PageToggle shown={shown} onShown={setShownPage} />
                  <DownloadButton name={pickedFile.name} onClick={() => download(pickedFile.name.split('/').pop()!, new TextEncoder().encode(pickedFile.code))} />
                </>
              }
            >
              {changed(pickedFile.name, pickedFile) && (
                <div className="flex flex-wrap items-center gap-x-3 gap-y-1 border-b border-slate-200 px-4 py-2 text-[13px] text-slate-500 dark:border-ink-800">
                  <span className="flex items-center gap-1.5">
                    <span className="h-1.5 w-1.5 rounded-full bg-accent-500 dark:bg-accent-400" />
                    {feature ? said.changedInDraft : said.changedIn(wanted ?? 0)}
                  </span>
                  <button type="button" onClick={() => setComparing((was) => !was)} className="text-accent-500 hover:underline" aria-expanded={comparing}>
                    {comparing ? said.hideChanges : said.showChanges}
                  </button>
                </div>
              )}

              {comparing && (
                <div className="border-b border-slate-200 p-4 dark:border-ink-800">
                  <ChangeList
                    before={(before ?? []).filter((f) => f.name === pickedFile.name)}
                    after={[pickedFile]}
                    theme={control.theme}
                    empty={said.noChanges}
                  />
                </div>
              )}

              {shown === 'preview' ? (
                <div className="p-5 sm:p-6">
                  <Markdown source={pickedFile.code} name={pickedFile.name} files={all} theme={control.theme}
                            onOpen={(name) => name.startsWith(folder) && go({ file: within(name, area) })} />
                </div>
              ) : (
                <div className="h-[34rem] min-h-0">
                  <CodeEditor path={`context:${pickedFile.name}`} value={pickedFile.code} language="markdown" theme={control.theme} diagnostics={[]} readOnly wrap />
                </div>
              )}
            </FilePane>
          ) : pickedFile ? (
            <Viewer
              selection={{ group: 'code', path: pickedFile.name }}
              files={all}
              listing={null}
              tools={editable && (
                <button
                  type="button"
                  onClick={() => control.edit(feature ? undefined : wanted ?? undefined, pickedFile.name)}
                  className="rounded-full p-1 text-slate-400 hover:bg-accent-500/10 hover:text-accent-500"
                  title={said.editInCode}
                  aria-label={said.editInCode}
                >
                  <IconCode className="h-3.5 w-3.5" />
                </button>
              )}
            />
          ) : (
            <div className="surface p-5">
              <Missing
                name={picked}
                agent={agent && !working}
                editable={editable && newest}
                onAsk={() => control.askAgent(feature?.key, missingPrompt(picked))}
                onWrite={() => write(picked, skeletonOf(picked))}
              />
            </div>
          )}
        </FileLayout>
      )}

      <Dialog
        title={said.saveTitle}
        open={asking}
        onClose={() => setAsking(false)}
        footer={
          <>
            <button type="button" onClick={() => setAsking(false)} className="btn-ghost">{said.cancel}</button>
            <button type="button" onClick={commit} className="btn-primary">{said.save}</button>
          </>
        }
      >
        <p className="text-slate-600 dark:text-slate-400">{said.saveText(lambda.latestVersion ?? 0)}</p>

        {clash != null && (
          <p className="flex gap-2 text-[13px] text-amber-700 dark:text-amber-400">
            <IconAlert className="mt-0.5 h-4 w-4 shrink-0" />
            {said.clash(clash)}
          </p>
        )}

        <label className="block text-sm">
          <span className="text-slate-600 dark:text-slate-400">{t.code.what}</span>
          <input
            autoFocus
            value={note}
            onChange={(event) => setNote(event.target.value)}
            onKeyDown={(event) => event.key === 'Enter' && commit()}
            maxLength={500}
            placeholder={words.placeholder}
            className="field mt-2"
          />
        </label>

        {lambda.activeVersion != null && (
          <label className="flex items-start gap-2.5 text-[13px]">
            <input type="checkbox" checked={online} onChange={(event) => setOnline(event.target.checked)} className="mt-0.5 accent-accent-500" />
            <span>
              <span className="text-slate-800 dark:text-slate-200">{said.alsoOnline}</span>
              <span className="block text-slate-500">{said.alsoOnlineNote}</span>
            </span>
          </label>
        )}
      </Dialog>
    </Section>
  );

  function missingPrompt(name: string): string {
    return name === DECISIONS ? said.docs.decisionsPrompt : name === TESTING ? said.tests.writePrompt : said.docs.writePrompt;
  }

  function skeletonOf(name: string): string {
    return name === PRODUCT ? said.skeleton.product : name === DECISIONS ? said.skeleton.decisions : name === TESTING ? said.skeleton.testing : '';
  }
}

/**
 * Writing a page: the markdown beside what it will look like on a wide
 * screen, and one or the other on a narrow one.
 */
function Writer({ files, writing, shown, onShown, onChange, onSave }: {
  files: LambdaFile[];
  writing: Writing;
  shown: 'write' | 'preview';
  onShown: (shown: 'write' | 'preview') => void;
  onChange: (text: string) => void;
  onSave: () => void;
}) {
  const control = useControl();
  const said = useEditorT().context;

  return (
    <div>
      <div className="mb-3 flex items-center gap-3 lg:hidden">
        <div role="radiogroup" aria-label={said.writeOrPreview} className="flex gap-1.5">
          {(['write', 'preview'] as const).map((view) => (
            <button key={view} type="button" role="radio" aria-checked={shown === view} onClick={() => onShown(view)} className={pill(shown === view)}>
              {view === 'write' ? said.write : said.preview}
            </button>
          ))}
        </div>
      </div>

      <p className="mb-2 font-mono text-xs text-slate-500">{writing.name}</p>

      <div className="grid gap-5 lg:grid-cols-2">
        <div className={`h-[36rem] min-h-0 border border-slate-200 dark:border-ink-800 ${shown === 'write' ? '' : 'hidden lg:block'}`}>
          <CodeEditor path={`context:${writing.name}`} value={writing.text} language="markdown" theme={control.theme} diagnostics={[]}
                      onChange={onChange} onSave={onSave} wrap />
        </div>
        <div className={`h-[36rem] overflow-y-auto border border-dashed border-slate-200 p-5 dark:border-ink-800 ${shown === 'preview' ? '' : 'hidden lg:block'}`}>
          <Markdown source={writing.text} name={writing.name} files={files} theme={control.theme} />
        </div>
      </div>
    </div>
  );
}

/** Nothing written at all in this part of the version. */
function Empty({ area, simple, agent, editable, onAsk, onWrite }: {
  area: Area;
  simple: boolean;
  agent: boolean;
  editable: boolean;
  onAsk: () => void;
  onWrite: () => void;
}) {
  const said = useEditorT().context;
  const words = area === 'docs' ? said.docs : said.tests;
  const Icon = area === 'docs' ? IconBook : IconBeaker;

  return (
    <div className="max-w-xl py-6">
      <div className="flex h-11 w-11 items-center justify-center bg-accent-500/10 text-accent-500 dark:text-accent-400">
        <Icon className="h-5 w-5" />
      </div>
      <h2 className="mt-5 text-base font-semibold">{simple ? said.docs.emptySimpleTitle : words.emptyTitle}</h2>
      <p className="mt-2 text-sm text-slate-600 dark:text-slate-400">
        {simple ? said.docs.emptySimple : words.emptyText((text) => <code className="font-mono text-[13px]">{text}</code>)}
      </p>
      <Buttons agent={agent} editable={editable && !simple} onAsk={onAsk} onWrite={onWrite}
               ask={simple ? said.docs.describe : words.ask} />
    </div>
  );
}

/** One page every version is meant to have, which this one does not. */
function Missing({ name, agent, editable, onAsk, onWrite }: {
  name: string;
  agent: boolean;
  editable: boolean;
  onAsk: () => void;
  onWrite: () => void;
}) {
  const said = useEditorT().context;

  const [title, text] = name === DECISIONS
    ? [said.docs.missingDecisions, said.docs.missingDecisionsText]
    : name === TESTING
      ? [said.tests.missing, said.tests.missingText]
      : [said.docs.missingProduct, said.docs.missingProductText];

  return (
    <div className="max-w-xl border-l-2 border-slate-300 py-1 pl-4 dark:border-ink-700">
      <h2 className="text-sm font-medium">{title}</h2>
      <p className="mt-1.5 text-[13px] text-slate-600 dark:text-slate-400">{text}</p>
      <Buttons agent={agent} editable={editable} onAsk={onAsk} onWrite={onWrite} ask={said.askPage} />
    </div>
  );
}

function Buttons({ agent, editable, ask, onAsk, onWrite }: {
  agent: boolean;
  editable: boolean;
  ask: ReactNode;
  onAsk: () => void;
  onWrite: () => void;
}) {
  const said = useEditorT().context;

  if (!agent && !editable) {
    return null;
  }

  return (
    <div className="mt-5 flex flex-wrap gap-2">
      {agent && (
        <button type="button" onClick={onAsk} className="btn-primary !px-4 !py-1.5 text-[13px]">
          <IconSpark className="h-3.5 w-3.5" />
          {ask}
        </button>
      )}
      {editable && (
        <button type="button" onClick={onWrite} className="btn-ghost !px-3 !py-1.5 text-[13px]">
          <IconPencil className="h-3.5 w-3.5" />
          {said.writeIt}
        </button>
      )}
    </div>
  );
}

/**
 * The simple view's way to change what is written about the app: telling
 * the agent, which keeps it up to date anyway, rather than editing it.
 */
function Correction({ agent, onAsk }: { agent: boolean; onAsk: () => void }) {
  const said = useEditorT().context.docs;

  return (
    <div className="mt-10 flex max-w-[46rem] flex-wrap items-center gap-x-4 gap-y-3 border-t border-slate-200 pt-5 dark:border-ink-800">
      <p className="min-w-0 flex-1 text-[13px] text-slate-500">{said.correctText}</p>
      {agent && (
        <button type="button" onClick={onAsk} className="btn-ghost !px-3 !py-1.5 text-[13px]">
          <IconSpark className="h-3.5 w-3.5" />
          {said.correct}
        </button>
      )}
    </div>
  );
}
