import { useEffect, useMemo, useState, type ReactNode } from 'react';

import { ApiError, api, type LambdaFile, type WorkspaceEntry, type WorkspaceListing } from '@genhttp-lambda/kit/api';
import { decode, download, encodeBytes, readable } from '@genhttp-lambda/kit/bytes';
import { IconChevronDown, IconDownload, IconFolder } from '@genhttp-lambda/kit/components/Icons';
import { bytes } from '@genhttp-lambda/kit/ui/format';
import { Loading } from '@genhttp-lambda/kit/ui/Loading';
import { Ago, pill } from '@genhttp-lambda/kit/ui/ui';
import { CodeEditor } from '../components/CodeEditor';
import { Markdown } from '../components/Markdown';
import { languageFor } from '../grammars';
import { useEditorT } from '../i18n';
import { useControl } from './context';
import { imageType } from './fileRules';

/**
 * The parts every place that shows files is built from: the code of a
 * version, its documentation and its tests, and the workspace. A tree of the
 * files on the left and the one picked beside it, the same in each - folders
 * first and closed until opened, a page of Markdown shown as it reads or as
 * it is written - so that what differs between them, whose files they are
 * and what may be done with them, is the only thing to notice.
 */

/**
 * Where the files of a workspace are read and written: the lambda's own, or
 * the copy a feature works on. The same calls either way, so the pages that
 * browse one browse the other.
 */
export interface WorkspaceAccess {
  list: () => Promise<WorkspaceListing>;
  read: (path: string) => Promise<{ path: string; content: string; size: number }>;
  /** Where a file is streamed from, for a download link. */
  url: (path: string) => string;
  upload: (path: string, content: Blob) => Promise<WorkspaceEntry>;
  remove: (path: string) => Promise<void>;
}

/** The workspace a control center shows: the feature's copy while it is opened on one, the lambda's otherwise. */
export function useWorkspace(): WorkspaceAccess {
  const { privateKey, feature } = useControl();
  const featureKey = feature?.info.key ?? null;

  return useMemo(() => ({
    list: () => api.workspace.list(privateKey, featureKey),
    read: (path) => api.workspace.read(privateKey, path, featureKey),
    url: (path) => api.workspace.url(privateKey, path, featureKey),
    upload: (path, content) => api.workspace.upload(privateKey, path, content, featureKey),
    remove: (path) => api.workspace.remove(privateKey, path, featureKey),
  }), [privateKey, featureKey]);
}

/** Where a selected file lives: in the version, as code or a resource, or in the data. */
export type Group = 'code' | 'resources' | 'data';

export interface Entry {
  path: string;
  size: number;
  modified?: string;
}

export interface Selection {
  group: Group;
  path: string;
}

// ------------------------------------------------------------------ layout

/**
 * The files and the one picked, side by side - on a phone the files above,
 * scrolling on their own rather than pushing the file out of reach.
 */
export function FileLayout({ label, nav, children }: { label: string; nav: ReactNode; children: ReactNode }) {
  return (
    <div className="flex min-h-0 flex-1 flex-col gap-4 lg:flex-row">
      <nav aria-label={label} className="flex max-h-96 shrink-0 flex-col gap-5 overflow-y-auto lg:max-h-none lg:w-72">
        {nav}
      </nav>
      <div className="flex min-h-[24rem] min-w-0 flex-1 flex-col">{children}</div>
    </div>
  );
}

/** A group of files with its name, whether the public can reach it, and an action. */
export function GroupList({ title, exposure, usage, action, children }: {
  title: string;
  exposure: ReactNode;
  usage?: string | false;
  action?: ReactNode;
  children: ReactNode;
}) {
  return (
    <section>
      <header className="flex items-center gap-2 px-1 pb-1">
        <h2 className="text-[13px] font-medium" title={usage || undefined}>{title}</h2>
        {exposure}
        <span className="ml-auto">{action}</span>
      </header>
      {children}
    </section>
  );
}

// -------------------------------------------------------------------- tree

interface Node {
  name: string;
  path: string;
  size: number;
  folder: boolean;
  /** A file that is expected and not there, shown so that it is missed. */
  absent: boolean;
  children: Node[];
}

/**
 * Paths into a tree, each folder weighing what it holds: folders first, then
 * the files that are read before the others - the snippet of the code, the
 * first page of the documentation - then the rest by name.
 */
function grow(entries: Entry[], folders: string[], pinned: string[], absent: string[]): Node[] {
  const root: Node = { name: '', path: '', size: 0, folder: true, absent: false, children: [] };

  const place = (path: string, size: number, folder: boolean, missing: boolean) => {
    const parts = path.split('/');
    let at = root;

    parts.forEach((part, depth) => {
      const here = parts.slice(0, depth + 1).join('/');
      const last = depth === parts.length - 1;

      let next = at.children.find((child) => child.name === part);

      if (!next) {
        next = { name: part, path: here, size: 0, folder: !last || folder, absent: last && missing, children: [] };
        at.children.push(next);
      }

      next.size += last ? size : 0;
      at = next;
    });
  };

  folders.forEach((folder) => place(folder, 0, true, false));
  entries.forEach((entry) => place(entry.path, entry.size, false, false));
  absent.filter((path) => !entries.some((entry) => entry.path === path)).forEach((path) => place(path, 0, false, true));

  const rank = (node: Node) => (pinned.includes(node.path) ? pinned.indexOf(node.path) : pinned.length);

  const settle = (node: Node): number => {
    if (node.folder) {
      node.size = node.children.reduce((total, child) => total + settle(child), 0);

      node.children.sort((a, b) =>
        a.folder !== b.folder ? (a.folder ? -1 : 1) : rank(a) - rank(b) || a.name.localeCompare(b.name));
    }

    return node.size;
  };

  settle(root);

  return root.children;
}

/** No paths, the same ones every time, so what is grown from them is not grown again. */
const NONE: string[] = [];

/** The folders a path is in: 'web/img/logo.png' is in 'web' and 'web/img'. */
function foldersOf(path: string): string[] {
  const parts = path.split('/');

  return parts.slice(0, -1).map((_, i) => parts.slice(0, i + 1).join('/'));
}

export function Tree({ entries, folders = NONE, selected, onSelect, empty, action, marked, markedLabel, pinned = NONE, absent = NONE, absentLabel }: {
  entries: Entry[];
  folders?: string[];
  selected: string | null;
  onSelect: (path: string) => void;
  empty: string;
  action?: (node: { path: string; folder: boolean }) => ReactNode;
  /** Files something is wrong with - what the compiler pointed at - marked so a mistake is seen before the file is opened. */
  marked?: Set<string>;
  markedLabel?: string;
  /** Files read before the others of their folder, in this order: the snippet, the first page. */
  pinned?: string[];
  /** Files every version is meant to have, shown where this one has none, so they are missed. */
  absent?: string[];
  absentLabel?: string;
}) {
  const nodes = useMemo(() => grow(entries, folders, pinned, absent), [entries, folders, pinned, absent]);

  /*
   * Closed until opened, so a version with a front end and its assets is a
   * handful of lines rather than a page of them. What is selected and what
   * the compiler complained about are opened to, and stay open: a folder the
   * reader opened is theirs to close.
   */
  const [open, setOpen] = useState<Set<string>>(() => new Set());

  const wanted = useMemo(() => [...(selected ? foldersOf(selected) : []), ...[...(marked ?? [])].flatMap(foldersOf)], [selected, marked]);

  useEffect(() => {
    setOpen((was) => (wanted.every((folder) => was.has(folder)) ? was : new Set([...was, ...wanted])));
  }, [wanted]);

  if (nodes.length === 0) {
    return <p className="px-1 text-[13px] text-slate-400">{empty}</p>;
  }

  const toggle = (path: string) =>
    setOpen((was) => {
      const next = new Set(was);

      if (next.has(path)) {
        next.delete(path);
      } else {
        next.add(path);
      }

      return next;
    });

  const render = (node: Node, depth: number): ReactNode => {
    const shut = node.folder && !open.has(node.path);
    // a closed folder that holds what is wrong says so, or the mark would be out of sight
    const faulty = node.folder ? shut && [...(marked ?? [])].some((path) => path.startsWith(`${node.path}/`)) : marked?.has(node.path);

    return (
      <li key={node.path}>
        <div
          className={`group flex items-center gap-1.5 pr-1 text-[13px] ${
            selected === node.path ? 'bg-accent-500/10 text-accent-700 dark:text-accent-400' : 'hover:bg-slate-100 dark:hover:bg-ink-850'
          }`}
          style={{ paddingLeft: `${0.25 + depth * 0.9}rem` }}
        >
          <button
            type="button"
            onClick={() => (node.folder ? toggle(node.path) : onSelect(node.path))}
            className="flex min-w-0 flex-1 items-center gap-1.5 py-1 text-left"
            aria-expanded={node.folder ? !shut : undefined}
            title={node.absent ? absentLabel : undefined}
          >
            {node.folder ? (
              <>
                <IconChevronDown className={`h-3 w-3 shrink-0 text-slate-400 transition-transform ${shut ? '-rotate-90' : ''}`} />
                <IconFolder className="h-3.5 w-3.5 shrink-0 text-slate-400" />
              </>
            ) : (
              <span className="w-3 shrink-0" />
            )}
            <span className={`truncate ${node.folder ? '' : 'font-mono'} ${node.absent ? 'text-slate-400 line-through decoration-slate-300 dark:decoration-ink-700' : ''}`}>
              {node.name}
            </span>
            {faulty && <span className="text-red-500" aria-label={markedLabel}>•</span>}
          </button>
          {!node.absent && <span className="shrink-0 text-[11px] tabular-nums text-slate-400">{bytes(node.size)}</span>}
          {action && !node.absent && <span className="inline-flex shrink-0 opacity-0 focus-within:opacity-100 group-hover:opacity-100">{action(node)}</span>}
        </div>

        {node.folder && !shut && node.children.length > 0 && <ul>{node.children.map((child) => render(child, depth + 1))}</ul>}
      </li>
    );
  };

  return <ul>{nodes.map((node) => render(node, 0))}</ul>;
}

// -------------------------------------------------------------------- pane

/** Whether a file is a page of Markdown, which can be read rendered. */
export const isMarkdown = (name: string) => /\.(md|markdown)$/i.test(name);

/** How a page of Markdown is shown: as it reads, or as it is written. */
export type PageView = 'preview' | 'source';

/** The pane a file is shown in: its name and size over it, what can be done with it at the right. */
export function FilePane({ name, meta, tools, children, grow = false }: {
  name: string;
  meta?: ReactNode;
  tools?: ReactNode;
  children: ReactNode;
  /** Whether it takes the height there is, as the code does, rather than what it shows. */
  grow?: boolean;
}) {
  return (
    <div className={`surface flex flex-col ${grow ? 'min-h-0 flex-1' : 'min-h-[20rem]'}`}>
      <header className="flex min-h-[2.75rem] items-center gap-3 border-b border-slate-200 px-3 py-1.5 dark:border-ink-800">
        <span className="min-w-0 truncate font-mono text-[13px]" title={name}>{name}</span>
        {meta && <span className="shrink-0 text-xs text-slate-400">{meta}</span>}
        <span className="ml-auto flex shrink-0 items-center gap-1">{tools}</span>
      </header>
      {children}
    </div>
  );
}

/** The switch between a page as it reads and as it is written, in the head of its pane. */
export function PageToggle({ shown, onShown }: { shown: PageView; onShown: (shown: PageView) => void }) {
  const said = useEditorT().files;

  return (
    <span role="radiogroup" aria-label={said.pageView} className="mr-1 flex gap-1">
      {(['preview', 'source'] as const).map((view) => (
        <button
          key={view}
          type="button"
          role="radio"
          aria-checked={shown === view}
          onClick={() => onShown(view)}
          className={`${pill(shown === view)} !px-2.5 !py-0.5 !text-xs`}
        >
          {view === 'preview' ? said.preview : said.source}
        </button>
      ))}
    </span>
  );
}

/** The download of a file of the version, which is in the page already. */
export function DownloadButton({ onClick, href, name }: { onClick?: () => void; href?: string; name: string }) {
  const said = useEditorT().files;
  const look = 'rounded-full p-1 text-slate-400 hover:bg-accent-500/10 hover:text-accent-500';

  return href ? (
    <a href={href} download={name.split('/').pop()} className={look} title={said.download} aria-label={said.download}>
      <IconDownload className="h-3.5 w-3.5" />
    </a>
  ) : (
    <button type="button" onClick={onClick} className={look} title={said.download} aria-label={said.download}>
      <IconDownload className="h-3.5 w-3.5" />
    </button>
  );
}

/** A picture, on the chequered ground that shows where it is transparent. */
export function Picture({ type, base64, name, className = 'max-h-[30rem]' }: { type: string; base64: string; name: string; className?: string }) {
  return (
    <div className="flex flex-1 items-center justify-center bg-[repeating-conic-gradient(#8881_0%_25%,transparent_0%_50%)] bg-[length:16px_16px] p-6">
      <img src={`data:${type};base64,${base64}`} alt={name} className={`max-w-full ${className}`} />
    </div>
  );
}

/** Past this a data file is not read into the page to be shown, only offered to download. */
const PREVIEW_BYTES = 2 * 1024 * 1024;

/**
 * What is selected, read only, shown as what it is: code as code, a page of
 * Markdown as it reads (or as it is written, on request), pictures as
 * pictures.
 */
export function Viewer({ selection, files, listing, tools }: {
  selection: Selection | null;
  files: LambdaFile[];
  listing: WorkspaceListing | null;
  /** What else can be done with the file, beside its download. */
  tools?: ReactNode;
}) {
  const control = useControl();
  const said = useEditorT().files;
  const [loaded, setLoaded] = useState<{ path: string; bytes: Uint8Array<ArrayBuffer> } | null>(null);
  const [failure, setFailure] = useState<string | null>(null);
  const [shown, setShown] = useState<PageView>('preview');

  const entry = selection?.group === 'data' ? listing?.files.find((f) => f.path === selection.path) : undefined;
  const entryPath = entry?.path;
  const entryModified = entry?.modified;
  const entrySize = entry?.size;

  const workspace = useWorkspace();

  // a data file is read when it is opened, never before: it can be a
  // megabyte, and the tree only needs its name
  useEffect(() => {
    setLoaded(null);
    setFailure(null);

    if (!entryPath || (entrySize ?? 0) > PREVIEW_BYTES) {
      return;
    }

    let alive = true;

    workspace
      .read(entryPath)
      .then((file) => alive && setLoaded({ path: file.path, bytes: new Uint8Array(decode(file.content)) }))
      .catch((error) => alive && setFailure(error instanceof ApiError ? error.message : said.fileFailed));

    return () => {
      alive = false;
    };
  }, [workspace, entryPath, entryModified, entrySize, said]);

  const empty = 'surface flex min-h-[20rem] flex-col';

  if (!selection || (selection.group === 'data' && !entry)) {
    return <div className={`${empty} items-center justify-center p-6 text-sm text-slate-500`}>{said.pick}</div>;
  }

  let name = selection.path;
  let text: string | null = null;
  let base64: string | null = null;
  let size = 0;

  if (selection.group === 'data') {
    size = entry?.size ?? 0;

    // a model or a dataset: the workspace does not limit how large a file
    // may be, and nothing is gained by pulling one into the page
    if (entry && entry.size > PREVIEW_BYTES) {
      return (
        <div className={`${empty} items-center justify-center gap-3 p-6 text-center text-sm text-slate-500`}>
          <p>{said.tooLarge(<span className="font-mono">{name}</span>, bytes(entry.size))}</p>
          <a href={workspace.url(entry.path)} download={name.split('/').pop()} className={pill(false)}>
            <IconDownload className="h-3.5 w-3.5" /> {said.download}
          </a>
        </div>
      );
    }

    if (failure) {
      return <div className={`${empty} p-6 text-sm text-red-500`}>{failure}</div>;
    }

    if (!loaded || loaded.path !== selection.path) {
      return <div className={`${empty} items-center justify-center`}><Loading>{said.readingFile(name)}</Loading></div>;
    }

    if (readable(loaded.bytes)) {
      text = new TextDecoder().decode(loaded.bytes);
    } else {
      base64 = encodeBytes(loaded.bytes);
    }
  } else {
    const file = files.find((f) => f.name === selection.path);

    if (!file) {
      return <div className={`${empty} p-6 text-sm text-slate-500`}>{said.missing(name)}</div>;
    }

    name = file.name;
    size = sizeOf(file);

    if (file.encoding === 'base64') {
      base64 = file.code;
    } else {
      text = file.code;
    }
  }

  const image = base64 && imageType(name);
  const page = text !== null && isMarkdown(name);

  return (
    <FilePane
      name={name}
      meta={<>{bytes(size)}{entry?.modified && <>, {said.saved} <Ago at={entry.modified} /></>}</>}
      tools={
        <>
          {page && <PageToggle shown={shown} onShown={setShown} />}
          {tools}
          {entry ? (
            <DownloadButton href={workspace.url(entry.path)} name={name} />
          ) : (
            <DownloadButton onClick={() => download(name, text !== null ? new TextEncoder().encode(text) : new Uint8Array(decode(base64!)))} name={name} />
          )}
        </>
      }
    >
      {page && shown === 'preview' ? (
        <div className="max-h-[34rem] overflow-y-auto p-5">
          <Markdown source={text!} name={name} files={selection.group === 'data' ? [] : files} theme={control.theme} />
        </div>
      ) : text !== null ? (
        <div className="h-[34rem] min-h-0">
          <CodeEditor path={`${selection.group}:${name}`} value={text} language={languageFor(name)} theme={control.theme} diagnostics={[]} readOnly />
        </div>
      ) : image ? (
        <Picture type={image} base64={base64!} name={name} />
      ) : (
        <p className="flex flex-1 items-center justify-center p-6 text-sm text-slate-500">{said.notText}</p>
      )}
    </FilePane>
  );
}

export function sizeOf(file: LambdaFile): number {
  return file.encoding === 'base64' ? Math.floor((file.code.length * 3) / 4) : new TextEncoder().encode(file.code).length;
}
