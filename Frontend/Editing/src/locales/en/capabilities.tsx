import type { ReactNode } from 'react';

type Node = ReactNode;

/**
 * What a lambda may use beyond its code - its capabilities: the database, the
 * workspace, the secrets, connecting to other servers and whatever the site
 * adds - in the section of that name, in both views, and wherever the editor
 * says that the code needs one.
 */
export const capabilities = {
  /** Behind the ⓘ beside the title of the full view's section. */
  hint:
    'What this lambda can use beyond its code. Its tier or the site operator decides what it may have; the ones that store data are turned on before use, and turning one off deletes what it stored.',

  /**
   * The platform's own, by id: the name and the one line about each in the
   * full view, and what each is to somebody who does not write code in the
   * simple view. A kind of data is named as its section is (data.kinds,
   * data.simple). One the site adds is named in its own words, as written.
   */
  builtIn: {
    database: {
      summary: 'A database of its own for records, through Entity Framework Core or SQL.',
      simpleSummary: 'Keeps what people enter - sign-ups, orders, entries - and lists it again later.',
      requestHint: 'Which records it keeps, and for whom.',
    },
    workspace: {
      summary: 'Files it writes and reads while it runs: uploads, exports, generated files.',
      simpleSummary: 'Keeps files people upload and files your app makes, such as pictures and exports.',
      requestHint: 'Which files it keeps, and how large they get.',
    },
    secrets: {
      summary: 'API keys, passwords and tokens, encrypted and read by name.',
      simpleSummary: 'Keeps keys and passwords for other services safe - nobody can read them again, not even the agent.',
      requestHint: 'Which services the keys are for.',
    },
    connectivity: {
      name: 'Connectivity',
      summary: 'Connections from its server-side code to other servers: HTTP requests, sockets, email.',
      simpleName: 'Other services',
      simpleSummary: 'Lets your app fetch data from other services on the internet, such as weather or payments.',
      requestHint: 'Which services it connects to, and why.',
    },
    agent: {
      name: 'Agent',
      summary: 'Runs AI agent tasks from server-side code to generate text, structured JSON, or files.',
      simpleName: 'AI assistant',
      simpleSummary: 'Lets your app summarize, classify, draft text, or create files with AI.',
      requestHint: 'What tasks your app runs with AI, and for whom.',
    },
  } as Record<string, { name?: string; summary: string; simpleName?: string; simpleSummary: string; requestHint: string }>,

  /** The pill beside a capability's name in the full view, by where it stands. */
  states: {
    /** It may use it and has it: allowed, and switched on where it stores data. */
    active: 'On',
    /** The same, for one that stores nothing and has nothing to switch. */
    allowed: 'Allowed',
    /** It may use it, once it is turned on. */
    available: 'Off',
    /** Its tier lets it ask the site operator. */
    requestable: 'Ask to use',
    pending: 'Requested',
    denied: 'Declined',
    /** Its tier does not offer it at all. */
    unavailable: 'Not in this tier',
  },

  /** Under the name: why it stands so. `ago` is a relative time, such as "3 days ago". */
  byTier: (tier: string) => `Included in ${tier}`,
  allowedAgo: (ago: Node) => <>Approved by the site operator {ago}</>,
  requestedAgo: (ago: Node) => <>Requested {ago} - waiting for the site operator</>,
  declinedAgo: (ago: Node) => <>Declined by the site operator {ago}</>,
  /** With the tiers that offer it, as the site calls them, joined: "Production". */
  offeredIn: (tiers: string) => `Available in ${tiers}, which the site operator moves lambdas to`,
  offeredNowhere: 'Not offered on this site',

  /** A small mark: the code of the version online, or of the newest - or of the draft - uses it. */
  used: 'Used by the code',
  /** The same, where it may not use it, or has it off: that code does not compile or fails. */
  usedButOff: 'Used by the code, but turned off - calls fail until it is turned on',
  usedButMissing: 'Used by the code, which won’t compile until it may use this',
  /** The dot beside the section's name in the sidebar. */
  wantedDot: 'The code uses something this lambda can’t use yet',

  /** Above what the owner said it is for, and what the site operator said. */
  purposeSaid: 'Your request',
  operatorSaid: 'Operator note',

  /** For one that stores data: how full it is, and opening it. */
  open: (name: string) => `Open ${name}`,
  /** Kept although it may no longer be used: the owner may still read and delete it. */
  kept: 'This lambda may no longer use it, but what it stored is kept until you turn it off.',
  switchLabel: (name: string) => `Turn ${name} on or off`,
  switchedOn: (name: string) => `${name} turned on. The lambda can use it from its next request.`,
  switchedOff: (name: string) => `${name} turned off, and what it stored deleted.`,
  confirmOff: (name: string) => `Turn off ${name}?`,
  confirmText: 'Everything it stored will be permanently deleted. This cannot be undone.',
  confirmCount: (what: string) => `Everything it stored (${what}) will be permanently deleted. This cannot be undone.`,
  confirmEmpty: 'It’s empty, so nothing will be lost.',
  inUse: 'The version online uses it and will fail until it’s turned on again.',
  deleteAndOff: 'Turn off and delete',
  keep: 'Cancel',
  switchFailed: 'Could not change this setting.',

  /** Asking the site operator, and taking it back. */
  ask: 'Request…',
  askAgain: 'Request again…',
  editRequest: 'Edit request…',
  withdraw: 'Withdraw',
  withdrawn: 'Request withdrawn.',
  giveUp: 'Give up…',
  /** The button that confirms it, in the dialog that asks. */
  giveUpConfirm: 'Give up',
  givenUp: (name: string) => `${name} given up.`,
  giveUpTitle: (name: string) => `Give up ${name}?`,
  giveUpText: 'Code that uses it stops working at once, and stops compiling. You can request it again later.',
  giveUpKeep: 'Keep it',
  askTitle: (name: string) => `Request ${name}`,
  purpose: 'What does this lambda need it for?',
  purposeHint: 'The site operator reads this to decide.',
  send: 'Send request',
  save: 'Save',
  cancel: 'Cancel',
  asked: 'Request sent. The site operator will review it.',
  askFailed: 'Could not send the request.',
  failed: 'Something went wrong.',
  readFailed: 'Could not load the capabilities.',
  loading: 'Loading capabilities…',
  demo: 'A demo has what its tier gives it - nothing to change here.',
  blocked: 'Nothing about a blocked lambda can be changed.',

  /** What counts as connecting, behind a disclosure in its row. */
  connecting: {
    title: 'What counts as connecting',
    covers: ['HttpClient and WebRequest', 'Sockets and WebSocket clients', 'Email (SmtpClient)', 'DNS lookups and ping', 'Loading XML from an address'],
    notCovered:
      'Browser-side requests aren’t restricted: the front end can call public APIs directly, and incoming requests, webhooks and WebSockets always work. Prefer the browser for public APIs that allow it.',
  },

  /** Daily quota shown in a capability row (such as Agent). */
  quota: {
    today: 'Queries today',
    unlimited: (used: number) => `${used} queries used today (no daily limit)`,
    disallowed: '0 queries allowed per day',
    resets: 'Resets daily at 00:00 UTC.',
  },

  /** Provider disclosure behind a collapsible section in a capability row. */
  disclosure: {
    title: 'AI provider and data handling',
    poweredBy: (agent: string) => `Powered by ${agent}.`,
    poweredByVendor: (agent: string, vendor: string) => `Powered by ${agent} (${vendor}).`,
  },

  /** In the dialog that says a deployment was refused, where the code uses what the lambda may not. */
  refused: 'This code needs a capability first',
  refusedText: 'It uses something this lambda may not use yet. Request it from the site operator in Capabilities.',
  openCapabilities: 'Open Capabilities',

  /** A draft's overview: its code uses something the app does not have. */
  draftNeeds: (names: string) => `This draft uses ${names}, which the app doesn’t have yet. It won’t go online until it does.`,

  /** The simple view: what the app can do, in plain words. */
  simple: {
    title: 'What your app can do',
    intro: 'Besides its pages, your app can keep things and talk to other services. Some of it needs the site operator’s permission first.',
    /** Where it stands, said plainly. */
    using: 'Your app uses this',
    ready: 'Ready when your app needs it',
    canAsk: 'Needs permission from the site operator',
    waiting: 'Waiting for permission',
    declined: 'The site operator said no',
    notHere: 'Not available for this app',
    ask: 'Ask for it',
    askAgain: 'Ask again',
    takeBack: 'Take back',
    taken: 'Your request was taken back.',
    youSaid: 'You said',
    theySaid: 'The site operator said',
    /** The title of the dialog that asks; what is asked for is named under it. */
    dialog: 'Ask the site operator',
    purpose: 'What does your app need it for?',
    purposeHint: 'A sentence is enough. The site operator reads it to decide.',
    send: 'Send',
    cancel: 'Cancel',
    asked: 'Sent. The site operator will look at it.',
    failed: 'Could not send it. Please try again.',
    /**
     * The tile on the overview: the app needs something it may not have yet. Its title is what the app needs, as
     * named in this list (Other services, Records) or by the site; under it one of these.
     */
    needsText: 'Your app uses this, and it needs the site operator’s permission first. Tell them in a sentence what it’s for.',
    needsWaitingText: 'Waiting for the site operator’s permission. The parts of your app that use it won’t work until then.',
    needsDeclinedText: 'The site operator said no. You can ask again, saying more about what your app needs it for.',
    /** In the dialog that says a change did not go online, where it needs permission first. */
    refused: 'Your change needs permission first',
    refusedText: 'It uses something your app may not use yet. Ask the site operator for it first.',
    openCapabilities: 'See what your app can do',
    /** Daily usage and provider note for the AI assistant in the simple view. */
    quotaUsed: (used: number, limit: number) => `${used} of ${limit} used today`,
    quotaUnlimited: (used: number) => `${used} used today`,
    quotaDisallowed: 'Daily limit is 0',
    quotaResets: 'Resets at 00:00 UTC',
    disclosure: (agent: string) => `Powered by ${agent}`,
    disclosureVendor: (agent: string, vendor: string) => `Powered by ${agent} (${vendor})`,
  },
};
