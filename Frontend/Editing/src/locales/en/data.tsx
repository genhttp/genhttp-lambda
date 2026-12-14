import type { ReactNode } from 'react';

type Node = ReactNode;

/** The data of a lambda: what it keeps rather than what it is - its database, its workspace and its secrets, a section each. */
export const data = {
  /** Behind the ⓘ beside the title of each kind's section - Database, Workspace, Secrets. */
  hint:
    'Runtime data belongs to the lambda and is shared across all versions. Deployments, rollbacks, and updates never touch it; it is only deleted if you delete the lambda or turn off that storage type. The database and workspace share a single storage quota.',
  featureHint:
    'This draft uses an isolated copy of your app’s data so preview testing never affects live records. It is deleted when the draft is finished or discarded.',
  recopy: 'Reset test data',
  recopyTitle: 'Replace test data with a fresh copy of live data',
  recopyConfirm: 'Reset test data?',
  recopyText:
    'Everything written in the preview will be replaced with a fresh copy of your app’s live data. Live data is not affected.',
  keepCopy: 'Keep current copy',
  recopied: 'Test data reset to a fresh copy.',
  recopyFailed: 'Could not reset test data.',
  copyContents: 'Test data contents',
  /** Each kind's name is the title of its section and its entry in the sidebar of the full view. */
  kinds: {
    database: {
      name: 'Database',
      count: (items: number) => (items === 1 ? '1 table' : `${items} tables`),
    },
    workspace: {
      name: 'Workspace',
      count: (items: number) => (items === 1 ? '1 file' : `${items} files`),
    },
    secrets: {
      name: 'Secrets',
      count: (items: number) => (items === 1 ? '1 secret' : `${items} secrets`),
    },
  } as Record<string, {
    name: string;
    count: (items: number) => string;
  }>,
  readFailed: 'Could not load data.',
  demo: 'Read-only demo data.',
  kept: 'This lambda may no longer use this, so nothing new is added. What it kept is still yours to read, download and delete. Switching it off under Capabilities deletes all of it.',
  contents: 'Workspace files',
  browse: 'Files',
  offBrowse: 'Workspace is off; no files are stored.',
  missingDot: 'Code requires a secret that is not set',

  /** The database: tables, and what is in them - read here, written by the lambda. */
  database: {
    contents: 'Tables',
    copyContents: 'Tables in test data',
    written: 'Written by your app. Open a row to correct or delete it.',
    writtenKept: 'Written by your app. Open a row to look at it or delete it.',
    empty: 'No tables yet',
    emptyText: 'Tables are created by SQL migrations in migrations/ applied by Evolve on startup. Once created, they appear here.',
    offTitle: 'Database is off',
    offText: 'Enable the database to store structured records using Entity Framework Core or SQL.',
    offWanted: 'Your code uses the database, which is currently off. Database calls will fail until you enable it.',
    howTo: 'Usage in code',
    howToText: (code: (text: string) => Node) => (
      <>
        Use {code('Database.GetConnectionAsync()')} for Entity Framework Core ({code('DbContext')}) or raw SQL.
        Place schema migrations in {code('migrations/')} for Evolve to apply on startup. Exported projects include the
        SQLite file at {code('database/database.db')}.
      </>
    ),
    copy: 'Copy',
    rows: (count: number) => (count === 1 ? '1 row' : `${count.toLocaleString()} rows`),
    notCounted: 'not counted',
    tablesGroup: 'Tables',
    viewsGroup: 'Views',
    migrations: 'Migrations',
    migrationsHint: 'Internal migration history tracked by Evolve, not app records.',
    columns: 'Columns',
    primaryKey: 'primary key',
    required: 'required',
    defaultsTo: (value: string) => `defaults to ${value}`,
    untyped: 'any type',
    newestFirst: 'Newest first',
    oldestFirst: 'Oldest first',
    sortBy: (column: string) => `Sort by ${column}`,
    page: (from: number, to: number, total: number) => `${from.toLocaleString()}–${to.toLocaleString()} of ${total.toLocaleString()}`,
    previous: 'Previous page',
    next: 'Next page',
    reload: 'Refresh',
    readFailed: 'Could not read this table.',
    noRows: 'No rows in this table yet.',
    pick: 'Select a table to browse its rows.',
    nullValue: 'NULL',
    bytes: (size: string) => `bytes · ${size}`,
    cut: (length: number) => `… ${length.toLocaleString()} characters total`,
    row: (number: number) => `Row ${number.toLocaleString()}`,
    openRow: 'View full row',
    close: 'Close',
    edit: 'Edit',
    save: 'Save',
    cancel: 'Cancel',
    deleteRow: 'Delete',
    confirmDelete: 'Delete this row? This cannot be undone.',
    saved: 'Row saved.',
    deleted: 'Row deleted.',
    saveFailed: 'Could not save the row.',
    deleteFailed: 'Could not delete the row.',
    noValue: 'No value',
    keyStays: 'Identifies the row, so it stays as it is.',
    notTyped: 'Too long or not text: it stays as it is.',
    keyUnreadable: 'This row cannot be changed here: its key could not be read whole.',
  },

  /** The secrets: written and replaced, never read back. */
  secrets: {
    add: 'Add secret',
    addTitle: 'Add secret',
    replaceTitle: (name: string) => `Replace ${name}`,
    setTitle: (name: string) => `Set ${name}`,
    name: 'Name',
    nameHint: 'Letters, digits, and underscores only; cannot start with a digit. Your code reads the secret by this name.',
    nameInvalid: 'Use letters, digits, and underscores only, and don’t start with a digit.',
    nameTaken: (name: string) => `${name} already exists. Saving will overwrite its value.`,
    value: 'Value',
    valuePlaceholder: 'Paste API key, password, or token',
    show: 'Show',
    hide: 'Hide',
    sealed: 'Once saved, the value can never be viewed again by you or by any agent. Only your code can read it.',
    inDraft: 'Applies to this draft’s test data only. Your live app’s secrets stay unchanged.',
    save: 'Save',
    cancel: 'Cancel',
    saved: (name: string) => `${name} saved. Your code can read it on the next request.`,
    saveFailed: 'Could not save secret.',
    replace: 'Replace',
    replaceHint: 'Set a new value',
    delete: (name: string) => `Delete ${name}`,
    deleteTitle: (name: string) => `Delete ${name}?`,
    deleteUsed: 'Your code reads this secret, so affected features will fail until it’s set again.',
    deleteUnused: 'Not currently referenced in your code.',
    deleteDraft: 'Deletes only this draft’s test copy.',
    deleteConfirm: 'Delete',
    deleted: (name: string) => `${name} deleted.`,
    deleteFailed: 'Could not delete secret.',
    used: 'used in code',
    usedHint: 'Referenced via Secret.ReadAsync or Secret.ExistsAsync.',
    unused: 'unused in code',
    unusedHint: 'No code currently references this name. Check the spelling if you expected it to be used.',
    set: (when: Node) => <>set {when}</>,
    hidden: 'Encrypted and hidden',
    missingTitle: (count: number) => (count === 1 ? '1 required secret is not set' : `${count} required secrets are not set`),
    missingText: (count: number): string => (count === 1 ? 'Code that reads it will fail until a value is set.' : 'Code that reads them will fail until values are set.'),
    contents: 'Stored secrets',
    copyContents: 'Secrets in test data',
    setIt: 'Set value',
    optionalTitle: 'Optional',
    optionalText: 'Your code checks for these secrets, but works without them.',
    empty: 'No secrets yet',
    emptyText: 'Store API keys, passwords, and tokens here instead of hardcoding them in source files.',
    howTo: 'Usage in code',
    howToText: (code: (text: string) => Node) => (
      <>
        Use {code('Secret.ReadAsync("NAME")')} to read a value and {code('Secret.ExistsAsync("NAME")')} to check if
        it’s configured. Exported projects read standard environment variables with the same names.
      </>
    ),
    copy: 'Copy',
    offTitle: 'Secrets are off',
    offText: 'Enable secrets to store encrypted API keys and passwords that only your code can read.',
    offWanted: (names: Node) => <>Your code references {names}. Enable secrets to configure them.</>,
    readFailed: 'Could not load secrets.',
  },

  /**
   * The data in the simple view, each kind a section once there is any in
   * it: what the app saved, its records, and the keys it uses - nothing about
   * files as a program has them. The names of the kinds - workspace,
   * database, secrets - are the titles of their sections and their entries
   * in the sidebar.
   */
  simple: {
    hint: 'Everything your app stores (records, saved files, and keys). This data stays safe across updates.',
    workspace: 'Saved by your app',
    workspaceText: 'Files created or uploaded while people use your app, such as images and documents.',
    workspaceSize: (files: string, size: string) => `${files}, ${size}`,
    more: (count: number) => `and ${count} more`,
    database: 'Records',
    databaseText: 'Entries saved by your app, such as sign-ups, votes, and bookings. Records stay intact whenever you update your app.',
    records: (count: number) => (count === 1 ? '1 record' : `${count.toLocaleString()} records`),
    noRecords: 'No records saved yet.',
    secrets: 'Keys and passwords',
    secretsText: 'Credentials your app uses for external services. Once saved, nobody can view them again, not even you or the agent.',
    needed: 'Required by your app',
    enter: 'Enter value',
    change: 'Update',
    enterTitle: (name: string) => `Enter ${name}`,
    changeTitle: (name: string) => `Update ${name}`,
    switchesOn: 'Saving this enables keys and passwords for your app.',
    saved: (name: string) => `${name} saved. Your app can use it right away.`,
    nothing: 'Nothing saved yet.',
    kept: 'Your app can no longer use this, so it saves nothing new here. What it saved before is still yours.',
  },
};
