import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useSearchParams } from 'react-router-dom';

import { ApiError, api, isDemo, type Diagnostic, type LambdaFile } from '@genhttp-lambda/kit/api';
import { decode, download } from '@genhttp-lambda/kit/bytes';
import { CodeEditor } from '../components/CodeEditor';
import { Diagnostics } from '../components/Diagnostics';
import { Dialog } from '@genhttp-lambda/kit/components/Dialog';
import { IconAlert, IconChevronDown, IconLayers, IconPlay, IconSpinner } from '@genhttp-lambda/kit/components/Icons';
import { useToast } from '@genhttp-lambda/kit/components/Toast';
import { useEditorT } from '../i18n';
import { languageFor } from '../grammars';
import { CloneMenu } from './CloneMenu';
import { useControl, type DataKind } from './context';
import { DownloadButton, FileLayout, FilePane, PageToggle, Picture, isMarkdown, sizeOf, type PageView } from './FileBrowser';
import { FileGroup } from './FileGroup';
import { ENTRY, areFilesDirty, imageType } from './fileRules';
import { bytes, servesResources } from '@genhttp-lambda/kit/ui/format';
import { Exposure } from './SummaryTab';
import { Loading } from '@genhttp-lambda/kit/ui/Loading';
import { Section, pill } from '@genhttp-lambda/kit/ui/ui';
import { Markdown } from '../components/Markdown';
import { useBeforeUnload } from './useBeforeUnload';
import { isCompiled, isResource } from './written';

type Busy = 'save' | 'check' | 'deploy' | null;

const INITIAL_FILES: LambdaFile[] = [{ name: ENTRY, code: '' }];

/**
 * The files of a version - or of a draft - and the place to change them by
 * hand.
 *
 * A version is its code and its resources, and both are any number of files
 * in any folders, so they are a tree rather than a strip of tabs: the code
 * first - its C# compiled, in any folder, everything else kept with it - and the
 * resources the code reads and serves after it, each with what it comes to
 * and whether anybody on the internet can reach it. The file picked is open
 * beside them, to be read or changed; checking, saving and deploying are the
 * section's actions. Saving asks what changed - the same note an agent leaves
 * - so a version written by hand reads as well in the history as one that was
 * not.
 *
 * The newest version is what is open, since that is what a change starts
 * from; an older one is picked from the pill under the title, and saving it
 * makes it the newest. Opened on a draft, it edits the draft instead: saving
 * replaces what the draft holds and puts it online at its preview address in
 * the same step, so there is one button rather than two that only make sense
 * to somebody who knows the difference.
 */
export function CodeTab({ onDirty }: { onDirty: (dirty: boolean) => void }) {
  const control = useControl();
  const { privateKey, lambda, versions, summary } = control;
  const feature = control.feature?.info ?? null;
  const featureKey = feature?.key ?? null;

  const t = useEditorT();
  const said = t.code;
  const toast = useToast();
  const [params, setParams] = useSearchParams();

  // what an agent works on is the newest, so that is where reading starts,
  // unless a particular version was asked for
  const requested = featureKey ? null : Number(params.get('version')) || lambda.latestVersion || lambda.activeVersion;

  const [loaded, setLoaded] = useState<number | null>(null);
  const [files, setFiles] = useState<LambdaFile[]>(INITIAL_FILES);
  const [saved, setSaved] = useState<LambdaFile[] | null>(null);
  const [active, setActive] = useState(ENTRY);
  const [diagnostics, setDiagnostics] = useState<Diagnostic[]>([]);
  const [built, setBuilt] = useState<'idle' | 'clean'>('idle');
  const [busy, setBusy] = useState<Busy>(null);
  const [reveal, setReveal] = useState<{ line: number; column: number; nonce: number }>();

  /** What was read last: the version or the draft whose files are open - nothing until the first are in. */
  const [ready, setReady] = useState<string | null>(null);

  /** How a page of Markdown is shown here, where it is written: as written, unless asked to show it as it reads. */
  const [page, setPage] = useState<PageView>('source');

  /** Whether the save dialog is open, and whether it deploys afterwards. */
  const [saving, setSaving] = useState<'save' | 'deploy' | null>(null);
  const [change, setChange] = useState('');

  /** Which save of the feature is open here, as this page knows it - to notice a save made elsewhere. */
  const [held, setHeld] = useState<number | null>(null);

  const current = files.find((file) => file.name === active) ?? files[0];
  const text = current?.code ?? '';
  const dirty = useMemo(() => areFilesDirty(files, saved), [files, saved]);

  useEffect(() => {
    onDirty(dirty);
  }, [dirty, onDirty]);

  useBeforeUnload(dirty);

  const setCode = useCallback((next: string) => {
    setFiles((all) => {
      const index = all.findIndex((file) => file.name === active);

      if (index < 0 || all[index].code === next) {
        return all;
      }

      const updated = all.slice();
      updated[index] = { ...all[index], code: next };
      return updated;
    });
  }, [active]);

  // a file asked for by name - from the documentation or the tests - is where reading starts
  const asked = params.get('file');

  const adopt = useCallback((incoming: LambdaFile[]) => {
    const usable = incoming.length > 0 ? incoming : INITIAL_FILES;

    setFiles(usable);
    setSaved(usable);
    setActive((was) => (asked && usable.some((file) => file.name === asked)
      ? asked
      : usable.some((file) => file.name === was) ? was : usable[0].name));
  }, [asked]);

  useEffect(() => {
    if (featureKey != null) {
      return;
    }

    if (requested == null) {
      setFiles(INITIAL_FILES);
      setSaved(INITIAL_FILES);
      return;
    }

    let alive = true;

    api
      .version(privateKey, requested)
      .then((content) => {
        if (alive) {
          adopt(content.files);
          setLoaded(requested);
          setReady(`version:${requested}`);
          setDiagnostics([]);
          setBuilt('idle');
        }
      })
      .catch((error) => {
        if (alive) {
          toast(error instanceof ApiError ? error.message : said.loadFailed, 'error');
        }
      });

    return () => {
      alive = false;
    };
  }, [privateKey, featureKey, requested, adopt, toast, said]);

  // bumped whenever a newer read starts or the effect/component cleans up, so
  // rapid feature switches never apply a stale response
  const featureRequest = useRef(0);

  useEffect(() => () => {
    featureRequest.current += 1;
  }, []);

  const readFeature = useCallback(async (key: string) => {
    const request = ++featureRequest.current;

    try {
      const content = await api.feature.get(privateKey, key);

      if (request !== featureRequest.current) {
        return;
      }

      adopt(content.files);
      setReady(`feature:${key}`);
      setHeld(content.feature.revision);
      setDiagnostics([]);
      setBuilt('idle');
    } catch (error) {
      if (request !== featureRequest.current) {
        return;
      }

      toast(error instanceof ApiError ? error.message : said.featureLoadFailed, 'error');
    }
  }, [privateKey, adopt, toast, said]);

  // a feature is read when it is opened
  useEffect(() => {
    if (!featureKey) {
      return;
    }

    void readFeature(featureKey);

    return () => {
      featureRequest.current += 1;
    };
  }, [featureKey, readFeature]);

  /*
   * Saved elsewhere since it was read here - by the agent, most likely, or in
   * another tab. Read again while nothing here is unsaved; otherwise said,
   * since saving would replace what was saved there.
   */
  const elsewhere = feature != null && held != null && feature.revision !== held;

  useEffect(() => {
    if (!featureKey || !elsewhere || dirty || busy !== null) {
      return;
    }

    void readFeature(featureKey);

    return () => {
      featureRequest.current += 1;
    };
  }, [elsewhere, dirty, busy, featureKey, readFeature]);

  /** Where a name was declared, and going there - only ever to a file of this lambda. */
  const goToDefinition = useCallback(
    async (line: number, column: number) => {
      if (!isCompiled(active)) {
        return;
      }

      try {
        const at = await api.definition(privateKey, files.filter((file) => isCompiled(file.name)), active, line, column);

        if (!at.file) {
          return;
        }

        if (at.file !== active) {
          setActive(at.file);
        }

        setReveal({ line: at.line + 1, column: at.column + 1, nonce: Date.now() });
      } catch {
        // nowhere to go is not worth interrupting anybody over
      }
    },
    [privateKey, files, active],
  );

  async function check() {
    setBusy('check');

    try {
      // the whole version, since what is checked is whether it could be
      // saved and deployed: its size, its names and what it serves as well
      const result = await api.check(privateKey, files);

      setDiagnostics(result.diagnostics);
      setBuilt(result.success ? 'clean' : 'idle');

      toast(result.success ? said.compiles : said.notYet, result.success ? 'success' : 'error');
    } catch (error) {
      toast(error instanceof ApiError ? error.message : said.checkFailed, 'error');
    } finally {
      setBusy(null);
    }
  }

  /** Stores what is in the editor, with the note, and puts it online if asked to. */
  async function commit(thenDeploy: boolean) {
    setSaving(null);
    setBusy(thenDeploy ? 'deploy' : 'save');

    try {
      let target = loaded ?? undefined;

      if (dirty) {
        const version = await api.save(privateKey, files, change.trim() || undefined);

        setSaved(files);
        setLoaded(version.version);
        setChange('');

        target = version.version;

        // what is open is the version just saved, from now on
        if (params.get('version')) {
          setParams((was) => {
            const next = new URLSearchParams(was);
            next.delete('version');
            return next;
          }, { replace: true });
        }
      }

      if (!thenDeploy) {
        await control.refresh();
        toast(said.saved(target));
        return;
      }

      const result = await api.deploy(privateKey, target);

      setDiagnostics(result.diagnostics);
      setBuilt(result.success ? 'clean' : 'idle');

      await control.refresh();

      toast(result.success ? said.isOnline(result.lambda?.activeVersion ?? target) : said.notOnline,
            result.success ? 'success' : 'error');
    } catch (error) {
      toast(error instanceof ApiError ? error.message : said.failed, 'error');
    } finally {
      setBusy(null);
    }
  }

  /** Stores what is in the editor as the feature's, and puts its preview online with it. */
  async function commitFeature() {
    if (!feature || !dirty) {
      return;
    }

    setBusy('deploy');

    try {
      // made from the save read here, and refused if another came in between
      const result = await api.feature.save(privateKey, feature.key, files, true, held ?? undefined);

      setSaved(files);
      setHeld(result.feature.revision);

      if (result.preview) {
        setDiagnostics(result.preview.diagnostics);
        setBuilt(result.preview.success ? 'clean' : 'idle');

        toast(result.preview.success ? said.previewOnline : said.previewRefused, result.preview.success ? 'success' : 'error');
      } else {
        toast(said.featureSaved);
      }

      await control.feature?.refresh();
    } catch (error) {
      toast(error instanceof ApiError ? error.message : said.failed, 'error');
    } finally {
      setBusy(null);
    }
  }

  // made again with every render, so it always saves what is in the editor
  // now - the editor holds on to the newest one
  function save() {
    if (busy) {
      return;
    }

    if (!dirty) {
      toast(said.unchanged);
      return;
    }

    if (feature) {
      // saved into a draft is saved to be tried, so its preview shows it
      void commitFeature();
    } else {
      setSaving('save');
    }
  }

  function deploy() {
    if (dirty) {
      setSaving('deploy');
    } else {
      void commit(true);
    }
  }

  function pickVersion(version: number) {
    if (dirty && !window.confirm(said.switchUnsaved)) {
      return;
    }

    setParams({ version: String(version) }, { replace: true });
  }

  const online = loaded != null && loaded === lambda.activeVersion;
  // a demo is there to be read: its files open, nothing in them changes
  const demo = isDemo(lambda.tier);
  const editable = !demo;
  const newer = !feature && lambda.latestVersion != null && loaded != null && lambda.latestVersion > loaded && !dirty;
  const showDiagnostics = diagnostics.length > 0 || built === 'clean';

  const { code, resources, serves, total } = useMemo(() => {
    const codeFiles: LambdaFile[] = [];
    const resourceFiles: LambdaFile[] = [];
    const compiledSources: string[] = [];
    let totalBytes = 0;

    for (const file of files) {
      totalBytes += sizeOf(file);

      if (isResource(file.name)) {
        resourceFiles.push(file);
      } else {
        codeFiles.push(file);

        if (isCompiled(file.name)) {
          compiledSources.push(file.code);
        }
      }
    }

    return {
      code: codeFiles,
      resources: resourceFiles,
      serves: servesResources(compiledSources.join('\n')),
      total: totalBytes,
    };
  }, [files]);

  const allowance = summary?.limits.buildBytes;

  /** A link to the section of a kind of data, which no version holds. */
  const opening = (kind: DataKind) => (text: string) => (
    <button type="button" onClick={() => control.openData(kind)} className="text-accent-500 hover:underline">
      {text}
    </button>
  );

  const faulty = useMemo(() => new Set(diagnostics.filter((d) => d.file).map((d) => d.file!)), [diagnostics]);
  const activeDiagnostics = useMemo(() => diagnostics.filter((d) => (d.file ?? ENTRY) === active), [diagnostics, active]);

  const binary = current?.encoding === 'base64';
  const image = binary ? imageType(active) : null;
  const markdown = !binary && isMarkdown(active);

  return (
    <Section
      flush
      title={
        <>
          {said.title}
          {/* the version is the pill under the title; a draft has none, so it is named here */}
          <span className="ml-2 text-sm font-normal text-slate-500">
            {feature ? said.inFeature(feature.name) : dirty && loaded != null ? said.version(loaded) : ''}
            {dirty ? said.edited : ''}
          </span>
        </>
      }
      hint={
        <>
          {demo && <>{said.demo} </>}
          {feature ? said.hintFeature((text) => <b>{text}</b>) : said.hint((text) => <b>{text}</b>)}
          {newer && <> {said.newer(lambda.latestVersion!)}</>}
        </>
      }
      actions={
        <>
          <CloneMenu lambda={lambda} feature={feature} />
          <button type="button" onClick={check} disabled={busy !== null} className="btn-ghost !px-3 !py-1.5 text-[13px]">
            {busy === 'check' && <IconSpinner />}
            {said.check}
          </button>
          {editable && feature && (
            <button type="button" onClick={save} disabled={busy !== null || !dirty} className="btn-primary !px-4 !py-1.5 text-[13px]" title={said.deployPreviewTitle}>
              {busy === 'deploy' && <IconSpinner />}
              {said.save}
            </button>
          )}
          {editable && !feature && (
            <>
              <button type="button" onClick={save} disabled={busy !== null || !dirty} className="btn-ghost !px-3 !py-1.5 text-[13px]" title="Ctrl+S">
                {busy === 'save' && <IconSpinner />}
                {said.save}
              </button>
              <button
                type="button"
                onClick={deploy}
                disabled={busy !== null || (!dirty && online)}
                className="btn-primary !px-4 !py-1.5 text-[13px]"
              >
                {busy === 'deploy' ? <IconSpinner /> : <IconPlay className="h-3.5 w-3.5" />}
                {said.deploy}
              </button>
            </>
          )}
        </>
      }
      pills={
        !feature && versions.length > 0 && loaded != null && (
          <label className={`${pill(true)} relative cursor-pointer pr-7`}>
            <span className="sr-only">{said.versionLabel}</span>
            <span>{said.shown(loaded, loaded === lambda.activeVersion, loaded === lambda.latestVersion)}</span>
            <IconChevronDown className="pointer-events-none absolute right-2.5 h-3.5 w-3.5" />
            <select
              value={loaded}
              onChange={(event) => pickVersion(Number(event.target.value))}
              className="absolute inset-0 cursor-pointer opacity-0"
            >
              {versions.map((v) => (
                <option key={v.version} value={v.version}>
                  {v.version}
                  {v.version === lambda.activeVersion ? said.optionOnline : ''}
                  {v.change ? ` - ${v.change.slice(0, 60)}` : ''}
                </option>
              ))}
            </select>
          </label>
        )
      }
    >
      {elsewhere && dirty && (
        <p className="mx-4 mb-3 flex items-start gap-2 text-[13px] text-amber-700 dark:text-amber-400 md:mx-0">
          <IconAlert className="mt-0.5 h-4 w-4 shrink-0" />
          <span>
            {said.changedElsewhere}{' '}
            <button type="button" onClick={() => feature && readFeature(feature.key)} className="font-medium underline">
              {said.readAgain}
            </button>
          </span>
        </p>
      )}

      {!feature && requested == null ? (
        <p className="mx-4 text-sm text-slate-500 md:mx-0">{said.noVersion}</p>
      ) : (
        /* until the first files are in, what would be an empty snippet says it is being read;
           a version picked later keeps the one before on the screen until it is there */
        ready === null ? (
          <Loading className="mx-4 py-10 md:mx-0">{said.reading}</Loading>
        ) : (
        <div className="mx-4 flex min-h-0 flex-1 flex-col md:mx-0">
          <FileLayout
            label={said.label}
            nav={
              <>
                <FileGroup
                  group="code"
                  title={said.codeGroup}
                  exposure={<Exposure open={false} why={said.codeWhy} />}
                  files={code}
                  active={active}
                  faulty={faulty}
                  editable={editable}
                  onSelect={setActive}
                  onChange={setFiles}
                  all={files}
                />

                <FileGroup
                  group="resources"
                  title={said.resources}
                  exposure={<Exposure open={serves} why={serves ? said.resourcesPublic : said.resourcesPrivate} />}
                  files={resources}
                  active={active}
                  faulty={faulty}
                  editable={editable}
                  onSelect={setActive}
                  onChange={setFiles}
                  all={files}
                />

                <div className="space-y-2 border-t border-slate-200 pt-3 text-[12.5px] leading-relaxed text-slate-500 dark:border-ink-800">
                  {allowance != null && <p>{said.usage(bytes(total), bytes(allowance))}</p>}
                  <p className="flex items-start gap-2">
                    <IconLayers className="mt-0.5 h-3.5 w-3.5 shrink-0 text-slate-400" />
                    <span>
                      {said.scope(opening('database'), opening('workspace'), opening('secrets'))}
                    </span>
                  </p>
                </div>
              </>
            }
          >
            <FilePane
              grow
              name={active}
              meta={current && bytes(sizeOf(current))}
              tools={
                current && (
                  <>
                    {markdown && <PageToggle shown={page} onShown={setPage} />}
                    <DownloadButton
                      name={active}
                      onClick={() => download(active.split('/').pop()!, binary ? new Uint8Array(decode(current.code)) : new TextEncoder().encode(current.code))}
                    />
                  </>
                )
              }
            >
              <div className="relative min-h-0 flex-1">
                {/* one editor for every file, so switching swaps what it shows
                    rather than building it again - which is what made it jump */}
                <CodeEditor
                  path={binary ? '\u0000binary' : active}
                  value={binary ? '' : text}
                  language={languageFor(active)}
                  theme={control.theme}
                  diagnostics={activeDiagnostics}
                  reveal={reveal}
                  onChange={binary || !editable ? undefined : setCode}
                  onSave={save}
                  readOnly={!editable}
                  onDefinition={goToDefinition}
                />

                {/* a page as it reads, over the editor rather than instead of it, so
                    going back to writing finds the cursor where it was */}
                {markdown && page === 'preview' && (
                  <div className="absolute inset-0 overflow-y-auto bg-white p-5 dark:bg-ink-900">
                    <Markdown source={text} name={active} files={files} theme={control.theme}
                              onOpen={(name) => files.some((file) => file.name === name) && setActive(name)} />
                  </div>
                )}

                {binary && (
                  <div className="absolute inset-0 flex flex-col items-center justify-center gap-3 bg-white px-6 text-center dark:bg-ink-900">
                    {image ? (
                      <Picture type={image} base64={current.code} name={active} className="max-h-[24rem]" />
                    ) : (
                      <p className="text-sm text-slate-500">{said.binary(bytes(sizeOf(current)))}</p>
                    )}
                  </div>
                )}
              </div>
            </FilePane>

            {showDiagnostics && (
              <div className="max-h-52 shrink-0 overflow-y-auto border-x border-b border-slate-200 dark:border-ink-800">
                <Diagnostics
                  diagnostics={diagnostics}
                  state={built}
                  onSelect={(diagnostic) => {
                    if (diagnostic.file && diagnostic.file !== active) {
                      setActive(diagnostic.file);
                    }

                    setReveal({ line: diagnostic.line, column: diagnostic.column, nonce: Date.now() });
                  }}
                />
              </div>
            )}
          </FileLayout>
        </div>
        )
      )}

      <Dialog
        title={saving === 'deploy' ? said.saveAndDeploy : said.saveVersion}
        open={saving !== null}
        onClose={() => setSaving(null)}
        footer={
          <>
            <button type="button" onClick={() => setSaving(null)} className="btn-ghost">
              {said.cancel}
            </button>
            <button type="button" onClick={() => commit(saving === 'deploy')} className="btn-primary">
              {saving === 'deploy' ? said.saveAndDeploy : said.save}
            </button>
          </>
        }
      >
        {/* saving from an older version makes it the newest, without what came after it */}
        {loaded != null && lambda.latestVersion != null && loaded < lambda.latestVersion && (
          <p className="flex gap-2 text-[13px] text-amber-700 dark:text-amber-400">
            <IconAlert className="mt-0.5 h-4 w-4 shrink-0" />
            {said.fromOlder(loaded, lambda.latestVersion)}
          </p>
        )}

        <label className="block text-sm">
          <span className="text-slate-600 dark:text-slate-400">{said.what}</span>
          <input
            autoFocus
            value={change}
            onChange={(event) => setChange(event.target.value)}
            onKeyDown={(event) => event.key === 'Enter' && commit(saving === 'deploy')}
            maxLength={500}
            placeholder={said.placeholder}
            className="field mt-2"
          />
        </label>

        {/* a version is saved for good; a feature is where a change is tried */}
        {lambda.activeVersion != null && (
          <p className="text-[13px] text-slate-500">
            {said.featureInstead((text) => (
              <button
                type="button"
                className="text-accent-500 hover:underline"
                onClick={() => {
                  setSaving(null);
                  // what was typed here goes into the feature rather than being lost
                  control.startFeature(loaded ?? undefined, dirty ? files : undefined);
                }}
              >
                {text}
              </button>
            ))}
          </p>
        )}
      </Dialog>
    </Section>
  );
}
