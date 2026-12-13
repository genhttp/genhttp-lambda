# The editor

Read whole before changing the editor's pages (`Frontend/Editing`): what its views show, how its sections are laid out, and what is loaded where. The panel shares its navigation. Part of the steering: the rules of [CLAUDE.md](../../CLAUDE.md) hold here too, and so do its marks - **(owner)** decided by the owner, not changed without asking; **(open)** chosen with the owner, open to change.

## The simple view's sections

The simple view has a section per kind of data (Records, Saved by your app,
Keys and passwords) only once the app keeps something there or, for keys,
its code waits for one. No switches, folders, code or column types there;
entering a key switches secrets on.

## What the sections show

- **No Stats section (owner)**: the overview sums the traffic up in a line;
  the figures are under Analytics. The overview does not repeat what was
  asked for a version: Versions does, beside the change.
- **Files are browsed alike (open)** - the code, the tests, the
  documentation and the workspace, with `control/FileBrowser.tsx`: a tree
  beside the file open, folders first and closed until they hold what is
  open **(owner)**; Markdown switches between its source and its page
  **(owner)** - Code opens it as written, the documentation and the tests
  as it reads. Tests and
  Docs open on their expected pages, which are pinned first and shown as
  missing where there is none.
- **Two versions are compared in a view of their own (owner)** (Versions,
  `?compare=&from=&file=`): the files changed beside one diff, two pickers
  and a swap. A version's row lists its files and leads there; it draws no
  diff itself. Kept to that - not an IDE.
- **The Change section is the box and the runs (owner)**: no hints or
  explanations around it.
- **The clone menu is the address and one line (owner)**: what the address
  holds, or the draft it clones; the rest is the documentation's.
- A deployment names its version as `vN`, under headings that say which
  number is which.
- **The records are read first (owner)**: the tables are a list above the
  rows of the one open; a row opens whole, and only then offers to change
  or delete it (see [data.md](data.md)).

## Code and the sidebar

- **The editor loads Monaco where code is shown, nowhere else**: through
  `monacoLoader.ts` (the code view, a diff, a code block in a page); nothing
  imports `monaco.ts` directly, what only names a grammar reads
  `grammars.ts`, and the editor's contributions are listed one by one, not
  `editor.all.js`. The simple view downloads it only for a code block on its
  About page.

- The full view's sidebar is **grouped** (overview and docs; sharing; develop;
  program and data; run). A new section joins its group, not the end. On a
  phone the sections are a bar that opens all of them, never a sideways
  scrolling row **(owner)** (`components/Navigation.tsx`, shared with the
  panel). The sidebar is drawn above the content (`z-20`), so a menu it
  opens is never under the page.
- **Loading is said alike (open)**, in the editor and the panel: the kit's
  `ui/Loading`, which shows itself only after a quarter of a second - a
  quick answer must not flicker **(owner)**.

## What the editor shares

- **Charts, ranked lists and copying are the kit's**, the same in the
  editor, the panel and the sites: `components/Chart` for a series over
  time, `ui/Columns` for a count per interval, `ui/Ranked` for the largest
  parts, all in `CHART_COLORS`; `ui/copy` (`useCopy`, `CopyButton`) for
  anything copied to the clipboard. A section does not draw its own, and
  what one needs that they lack is added there.
- **Asking the agent is the kit's (`Frontend/Kit/src/agent/`)**, the same in the
  Change section and the workspace on `/build`: following a run
  (`useAgentStream`), the go-online switch this browser remembers
  (`useRememberedOnline`), when the allowance starts again
  (`useAllowanceReset`), what a box for the agent does - growing, the keys
  that send, files pasted, dropped or picked (`usePromptComposer`,
  `AttachedFiles`) - and how a change ended (`classifyChangeOutcome`). **The
  box is one (owner)** (`agent/Composer`), in the look the Change section
  had. Its layout is open: the words, then a bar with the file to attach,
  what a page adds (going online, the agent's options), the allowance and
  send - or stop while a run is under way. Each page says an
  outcome's kind in its own words and tone (`control/change/verdict.ts`, `workspace/Turns.tsx`, and
  the editor's toast when a change ends, `editor/finishedToast.ts`, tested
  under node beside it as the classifier is): a rule about what a run's
  records mean goes into the classifier, never into one page; a new kind
  fails the build until each of them says it.
- A section that grows past one concern becomes a folder of its own
  (`control/analytics/`, `control/database/`, `control/change/`): the tab,
  and a file per part.
