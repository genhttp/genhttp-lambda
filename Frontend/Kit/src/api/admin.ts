/**
 * The operator's panel: the installation's lambdas and what it decides about
 * each, its room, its blocks, its settings and limits, the build agent, the
 * branding and shared files, the guide and the usage report. Every call is
 * behind the admin token.
 */

import { request, withToken } from './client';
import type { RunFile } from './agent';
import type { LambdaActivity, LambdaTraffic } from './analytics';
import type { AdminBranding, BrandPreview, SharedFile, SharedFiles } from './branding';
import type { Feature } from './features';
import type { CapabilityRule, CapabilityStatus, LambdaCapability } from './capabilities';
import type { Activation, DeploymentResult, Lambda, LambdaSummary, VersionContent, VersionInfo } from './lambdas';
import type { ShowcaseEntry } from './showcase';
import type { SourceSettings } from './sources';

/** How many lambdas have a capability, the demos left out. */
export interface CapabilityCount {
  /** May use it, by their tier's rule or the operator's decision. */
  granted: number;
  /** Of those, have it: switched on, for one that keeps data. */
  active: number;
  /** Keep data of it switched on although they may no longer use it. */
  kept: number;
  pending: number;
  declined: number;
}

/** A capability as the operator sets it up: what each tier allows of it, and how many lambdas have it. */
export interface AdminCapability {
  id: string;
  name: string;
  summary: string;
  requestHint?: string | null;
  builtIn: boolean;
  stateful: boolean;
  enabledByDefault?: boolean | null;
  /** By tier: Sandbox, Production, System, Demo. */
  rules: Record<string, CapabilityRule>;
  /** The tiers whose lambdas have an owner who could ask: the only ones where its rule may be Ask. */
  askable: string[];
  /** Whether the operator saved its rules. */
  saved: boolean;
  /** Whether some tier allows it or lets its lambdas ask; one no tier offers is disabled. */
  offered: boolean;
  counted?: CapabilityCount | null;
  /** What a lambda allowed it chooses of what it reaches through it - "which servers it connects to …" - whatever its request says. */
  chooses?: string | null;
}

/** A lambda's request for a capability, or what the operator decided about one. */
export interface AdminCapabilityRequest {
  publicKey: string;
  tier: string;
  activeVersion?: number | null;
  blocked?: string | null;
  capability: string;
  name: string;
  /** Whether it keeps data, which allowing it may give room to. */
  stateful: boolean;
  status: CapabilityStatus;
  /** Whether the lambda may use it now. */
  granted: boolean;
  /** What its tier allows of it while nothing was decided. */
  rule: CapabilityRule;
  changed?: string | null;
  /** What the owner said it is for, asking - absent where the operator decided without being asked. */
  purpose?: string | null;
  note?: string | null;
  /** Whether the code online, or the newest, uses it, as far as what is written tells. */
  uses: boolean;
  /** What the lambda's code chooses through it once allowed, whatever its request says; absent where it chooses nothing. */
  chooses?: string | null;
}

export interface AdminCapabilityRequests {
  /** Waiting for a decision, the longest waiting first. */
  requested: AdminCapabilityRequest[];
  /** What was decided, the newest first. */
  decided: AdminCapabilityRequest[];
}

/** What the operator decides about one lambda's capability. */
export interface CapabilityDecision {
  allow: boolean;
  note?: string | null;
  /** Allowing, the room its data may take from now on, in bytes. */
  dataBytes?: number | null;
}

export interface LambdaOverview {
  publicKey: string;
  /** The editor key. Served only to a request carrying the admin token. */
  privateKey: string;
  requests: number;
  failed: number;
  lastSeen?: string;
  tier: string;
  /** What the installation calls its tier; absent for its own name. */
  tierLabel?: string | null;
  created: string;
  modified: string;
  activeVersion?: number;
  latestVersion?: number;
  versions: number;
  deployedUntil?: string;
  keptUntil?: string;
  domain?: string;
  domainServed: boolean;
  /** Since when it is blocked; absent while it is not. */
  blocked?: string;
  /** The capabilities keeping no data it may use, and those it asked for. */
  capabilities?: { granted: string[]; requested: string[] } | null;
  /** Which of the platform's features it uses. */
  uses?: AdminLambdaUses | null;
  /** When it was last visited, as the platform writes it down - at most hourly. */
  visited?: string | null;
}

/** Which of the platform's features a lambda uses, as far as the platform's database tells. */
export interface AdminLambdaUses {
  database: boolean;
  /** Comes switched on: true unless its owner switched it off. */
  workspace: boolean;
  secrets: boolean;
  /** Since when its visits are counted; absent while they are not. */
  analyticsSince?: string | null;
  showcase: boolean;
  /** Its code is published at /source. */
  source: boolean;
  /** Features (drafts) open. */
  drafts: number;
  view: 'Full' | 'Simple';
}

/** One lambda in full, for the page the panel shows it on. */
export interface AdminLambdaDetail {
  lambda: Lambda;
  traffic: LambdaTraffic;
  versions: VersionInfo[];
  activations: Activation[];
  tiers: string[];
  /** Its block, while it has one. */
  block?: { since: string; reason?: string | null } | null;
  /** The addresses it was changed from lately, most recent first. */
  editorAddresses: EditorAddress[];
  /** The address the panel asks from, as a block would cover it; absent on one of the installation's own networks. */
  you?: string | null;
  /** Where each capability stands for it, and whether the code online, or the newest, uses it. */
  capabilities?: LambdaCapability[] | null;
  /** The owner's overview of it, as the editor shows it. */
  summary?: LambdaSummary | null;
  uses?: AdminLambdaUses | null;
  /** Its entry in the showcase, while it has one. */
  showcase?: ShowcaseEntry | null;
  /** How its code is published, where its owner ever published it. */
  source?: SourceSettings | null;
  /** Its features (drafts), the most recently changed first. */
  features?: Feature[] | null;
  /** How busy it is on a typical day by the hour. */
  typicalDay?: TypicalDay | null;
  /** What the last optimization of its database did. */
  optimization?: OptimizationRecord | null;
  /** Its problems that are open or dismissed, the open ones first - at most five, without details. */
  problems?: AdminProblem[] | null;
}

/** What a problem is about. */
export type ProblemKind = 'lambda-build' | 'demo' | 'job' | 'usage-report' | 'secrets' | 'orphaned-data';

/** Where a problem stands: waiting, silenced while its cause lasts, or over. */
export type ProblemState = 'open' | 'dismissed' | 'resolved';

/** One thing a build said, as a problem keeps it. */
export interface ProblemDiagnostic {
  severity: string;
  id: string;
  message: string;
  file?: string | null;
  line: number;
  column: number;
}

/** Something that keeps going wrong on the installation, as every server of it saw it. */
export interface AdminProblem {
  id: number;
  kind: ProblemKind;
  state: ProblemState;
  /** The lambda it is about, by the key it had - kept after it was deleted. */
  lambda?: { publicKey: string; version?: number | null; deleted: boolean } | null;
  summary: string;
  firstSeen: string;
  lastSeen: string;
  occurrences: number;
  /** What was last seen of it; only where one problem is read. */
  details?: { name?: string | null; message?: string | null; diagnostics: ProblemDiagnostic[]; omitted: number } | null;
  /** What only the operator is shown: the servers and releases that saw it, and what became of it. */
  trail: {
    nodes: string[];
    releases: string[];
    newestRelease: string;
    dismissed?: string | null;
    dismissedNote?: string | null;
    resolved?: string | null;
    resolution?: 'healed' | 'deployed' | 'offline' | 'blocked' | 'deleted' | 'operator' | 'disabled' | null;
    resolvedNote?: string | null;
  };
}

/** A page of problems, the one seen last first. */
export interface AdminProblemPage {
  problems: AdminProblem[];
  matched: number;
  page: number;
  pages: number;
  counts: { open: number; dismissed: number; resolved: number };
}

/** Which problems to list; each left out takes them all. */
export interface ProblemQuery {
  state?: ProblemState | 'all';
  kind?: ProblemKind | '';
  lambda?: string;
  page?: number;
}

/** The lambdas of the installation, counted - the demos apart and in nothing else. */
export interface AdminCensus {
  taken: string;
  total: number;
  demos: number;
  online: number;
  offline: number;
  blocked: number;
  /** By tier name: Sandbox, Production, System, Demo. */
  tiers: Record<string, number>;
  createdDay: number;
  createdWeek: number;
  createdMonth: number;
  activeMonth: number;
  /** Going offline, or removed, within seven days unless used. */
  goingOffline: number;
  removed: number;
  /** Either, each counted once: what the listing's expiring state lists. */
  expiring: number;
  uses: {
    database: number;
    workspace: number;
    secrets: number;
    analytics: number;
    showcase: number;
    source: number;
    domain: number;
    drafts: number;
    connects: number;
    /** Wait for a decision on a capability - any. */
    requested: number;
  };
  /** How many have each capability, the platform's own first. */
  capabilities?: (CapabilityCount & { id: string; name: string; builtIn: boolean; stateful: boolean })[] | null;
  simple: number;
  full: number;
  versions: number;
  /** Versions saved in the last thirty days, by origin. */
  saved: Record<string, number>;
  /** Of those, what the agent of this installation wrote, by model and by effort - every one, at zero where none. */
  agentModels: Record<string, number>;
  agentEfforts: Record<string, number>;
  /** The same by every value of every option of the agent's, by option. */
  agentOptions?: Record<string, Record<string, number>> | null;
}

/** Aggregate usage of the built-in agent capability by deployed lambdas, without naming lambdas or prompts. */
export interface AgentTaskUsage {
  queries: number;
  completed: number;
  failed: number;
  seconds: number;
  lambdas: number;
}

/** How the agent was used over some days: runs and their time, by option - never what they were about. */
export interface AgentUsage {
  days: number;
  runs: number;
  builds: number;
  seconds: number;
  options: { option: string; values: { value: string; runs: number; seconds: number }[] }[];
  tasks?: AgentTaskUsage | null;
  /** The runs of the panel's assistant, in none of the figures above; absent where there were none. */
  operator?: {
    runs: number;
    seconds: number;
    options: { option: string; values: { value: string; runs: number; seconds: number }[] }[];
    inputTokens?: number | null;
    outputTokens?: number | null;
  } | null;
}

/** The volume of the data directory. */
export interface AdminDisk {
  size: number;
  free: number;
}

/** The installation at a glance, for the operator's dashboards. */
export interface AdminOverview {
  lambdas: AdminCensus;
  attention: {
    /** Requests for capabilities that wait for a decision, and since when the oldest does. */
    requestsWaiting: number;
    requestsWaitingSince?: string | null;
    addressBlocks: number;
    youAreBlocked: boolean;
    usageReports: boolean;
    /** The open problems, and the lambdas the newest are about. */
    problems: { open: number; lambdas: string[]; kinds: ProblemKind[] };
  };
  disk?: AdminDisk | null;
  newest: LambdaOverview[];
  /** Lambdas with server errors in the last hour, the most first. */
  failing: LambdaActivity[];
  /** Whether the panel has an assistant, which decides whether there is a section for it. */
  assistant?: boolean;
}

/** What one lambda takes of the room. */
export interface AdminLambdaStorage {
  publicKey: string;
  tier: string;
  dataBytes: number;
  allowedBytes: number;
  versionBytes: number;
  draftBytes: number;
  otherBytes: number;
  totalBytes: number;
}

/** The room the installation has, and what takes it. */
export interface AdminStorage {
  directory: string;
  disk?: AdminDisk | null;
  /** When the parts were measured; the walk runs hourly. */
  measured?: string | null;
  parts: { kind: string; bytes: number; files: number }[];
  lambdas: number;
  largest: AdminLambdaStorage[];
  /** Lambdas whose data is beyond their tier's allowance. */
  over: AdminLambdaStorage[];
}

/** What the listing of the lambdas is narrowed to and ordered by. */
export interface AdminQuery {
  search?: string;
  tier?: string;
  state?: string;
  /** Every one of these: database, workspace, secrets, analytics, showcase, source, domain, drafts, connects, requested. */
  uses?: string[];
  view?: string;
  /** Created in the last this many days. */
  created?: number;
  sort?: string;
  /** The installation's demos as well; they are left out unless this or the Demo tier asks for them. */
  demos?: boolean;
  page?: number;
}

/** An address a lambda was changed from with its editor key. */
export interface EditorAddress {
  address: string;
  /** What a block of it covers: the address, or the /64 of an IPv6 one. */
  range: string;
  firstSeen: string;
  lastSeen: string;
  /** Whether a block covers it now. */
  blocked: boolean;
}

/** An address the server refuses before anything else - apart from the panel. */
export interface AddressBlock {
  id: number;
  /** An IPv4 address, or the /64 of an IPv6 one. */
  address: string;
  reason?: string | null;
  /** The lambda it was blocked for, by the key it had then. */
  lambda?: string | null;
  created: string;
  expires: string;
  /** Requests it refused since the server came up. */
  refused: number;
  lastRefused?: string | null;
}

export interface AddressBlockListing {
  blocks: AddressBlock[];
  /** The address the panel asks from, as a block would cover it. */
  you?: string | null;
}

export interface AdminListing {
  lambdas: LambdaOverview[];
  total: number;
  deployed: number;
  /** How many the search matched; the pages are counted from this. */
  matched: number;
  page: number;
  pages: number;
}

/** What the operator can switch on or off, and choose, in the panel. */
export interface AdminSettings {
  /** Whether the platform optimizes the databases itself, each in its quiet hours. */
  optimizeDatabases: boolean;
  /** Who the installation is for: cloud, home or enterprise. */
  profile: string;
  /** The profiles the operator may choose among; none where the host decided. */
  profiles: string[];
}

/** What the operator changes in the settings: what is left out stays as it is. */
export type AdminSettingsChange = Partial<Pick<AdminSettings, 'optimizeDatabases' | 'profile'>>;

/** What the agent system says of itself. */
export interface AgentRunner {
  reachable: boolean;
  /** This installation's runs it works on now, and that wait. */
  running: number;
  queued: number;
  /** How many runs it works on at once, every installation's together, where it says. */
  concurrency?: number | null;
  /** Whatever else it says of itself, as label and value - never a credential. */
  facts?: { label: string; value: string }[] | null;
}

/** One value of an option of the agent's. */
export interface AdminAgentValue {
  name: string;
  label: string;
  description?: string | null;
}

/** One option of the agent's, as its integration has it, with its integration default. */
export interface AdminAgentOption {
  name: string;
  label: string;
  values: AdminAgentValue[];
  default: string;
}

/** What a run may take: seconds and steps, zero for no limit, absent for what the agent holds a run to. */
export interface AgentLimits {
  seconds?: number | null;
  steps?: number | null;
}

/** What the agent of the installation is, where it sends what, and what it does. */
export interface AgentDescription {
  agent: string;
  vendor?: string | null;
  destinations: { name: string; address: string; what: string }[];
  web: 'none' | 'named' | 'any';
  searches: boolean;
  webPolicy?: string | null;
  attachments?: string[] | null;
  returnsFiles: boolean;
  asks: boolean;
  cancels: boolean;
}

/** App-task execution capabilities of the installation's agent integration. */
export interface AgentTaskSupport {
  available: boolean;
  limits: { time: boolean; steps: boolean; defaultSeconds?: number | null; defaultSteps?: number | null };
  defaultOptions?: Record<string, string> | null;
}

/** What the operator decided about the build agent, and how its runner is. */
export interface AdminAgentSettings {
  /** Whether /build builds new apps, where there is an agent. */
  builds: boolean;
  /** Whether owners may ask the agent about their apps, where there is an agent. */
  changes: boolean;
  /** How many builds and changes one address may ask for in a day - a limit, set under Limits. */
  perDay: number;
  /** Where the runner listens; absent without one. */
  url?: string | null;
  /** What the agent system says of itself; absent without one, and in the answer to a change. */
  runner?: AgentRunner | null;
  /** Every option of the agent's, with its values and integration default. */
  options?: AdminAgentOption[] | null;
  /** Operator-selected default options for build and change runs; omitted entries use integration defaults. */
  defaults?: Record<string, string> | null;
  /** What a build or change run may take. */
  limits?: AgentLimits | null;
  /** Which limits the agent holds a build or change run to, and to what by default. */
  limitSupport?: { time: boolean; steps: boolean; defaultSeconds?: number | null; defaultSteps?: number | null } | null;
  /** What the agent is and where it sends what; absent without an agent. */
  agent?: AgentDescription | null;
  /** App-task capabilities of the agent integration for deployed lambdas; absent where unsupported. */
  taskSupport?: AgentTaskSupport | null;
  /** Operator-selected default options for app tasks; empty entries use integration defaults. */
  taskOptions?: Record<string, string> | null;
  /** Operator-selected maximum timeout (seconds) and turns for app tasks. */
  taskLimits?: AgentLimits | null;
  /** Whether the panel has an assistant: the agent takes runs for the operator. */
  assistant?: boolean;
  /** Operator-selected options for the runs of the assistant; omitted entries use integration defaults. */
  operatorOptions?: Record<string, string> | null;
  /** What a run of the assistant may take. */
  operatorLimits?: AgentLimits | null;
}

/** What the operator decides about the build agent; what is left out stays as it is. */
export interface AdminAgentChange {
  builds?: boolean;
  changes?: boolean;
  /** Default option overrides for build and change runs (empty value clears back to integration default). */
  defaults?: Record<string, string | null>;
  limits?: AgentLimits;
  taskOptions?: Record<string, string | null>;
  taskLimits?: AgentLimits;
  operatorOptions?: Record<string, string | null>;
  operatorLimits?: AgentLimits;
}

/** One run of the agent, as the panel lists it. */
export interface AdminAgentRun {
  /** The start of its id, as the log names it - never the whole. */
  ref: string;
  kind: 'build' | 'change';
  /** The lambda it was about or made, by public key. */
  lambda?: string | null;
  state: string;
  ending?: string | null;
  prompt: string;
  options?: Record<string, string> | null;
  created: string;
  seconds?: number | null;
  attachments?: RunFile[] | null;
  files?: RunFile[] | null;
  inputTokens?: number | null;
  outputTokens?: number | null;
  cost?: number | null;
  currency?: string | null;
  /** What went wrong, in the words of whatever it went wrong in. */
  detail?: string | null;
}

/**
 * How busy the installation, or a lambda, is on a typical day by the hour -
 * an indication, not a measurement.
 */
export interface TypicalDay {
  /** Whether enough was counted to tell the hours apart. */
  known: boolean;
  /** The requests of each hour of a typical day in UTC, from midnight on: 24 numbers. */
  hours: number[];
  /** The first hour of the quietest stretch, in UTC. */
  quietFrom: number;
  /** How many hours the quietest stretch is. */
  quietLength: number;
  /** What share of a typical day's requests falls into it, from 0 to 1. */
  quietShare: number;
  /** When counting began; absent before anything was counted. */
  since?: string | null;
  /** When what was counted was last written down. */
  updated?: string | null;
}

/** What keeping a database in shape last did. */
export interface OptimizationRecord {
  optimized: string;
  millis: number;
  /** The room it took before, in bytes. */
  before: number;
  after: number;
  /** What was done, as the database calls it. */
  steps: string[];
  /** What was left out, and why. */
  skipped: string[];
  failure?: string | null;
}

/** Whether the platform keeps the databases in shape, and how that went lately. */
export interface OptimizationOverview {
  enabled: boolean;
  /** The platform's own records and analytics, the last time. */
  platform?: OptimizationRecord | null;
  /** Lambdas' databases optimized in the last day, how many of them failed, and what they gave back. */
  lambdas: number;
  failed: number;
  freed: number;
  /** When a lambda's database was last optimized. */
  last?: string | null;
  /** The hour of the day in UTC a database whose quiet hours are not known is optimized from, for three hours. */
  fallbackFrom: number;
}

/** The section the operator wrote into the guide, for the agents that build on the installation. */
export interface AdminGuideSection {
  /** Its title: the heading agents find it under. */
  title: string;
  /** Its text, Markdown, as kept. */
  text: string;
  /** How large the text is in UTF-8. */
  bytes: number;
}

/** The guide agents read first over MCP, and the operator's section of it. */
export interface AdminGuide {
  /** The guide as an agent reads it from platform_guide right now: Markdown, the operator's section first. */
  guide: string;
  /** How large the guide is in UTF-8 - what an agent's client is handed with every call. */
  bytes: number;
  /** The operator's section; none while there is none. */
  section: AdminGuideSection | null;
  limits: { title: number; textBytes: number };
}

/** The installation's daily usage report, and how the last one fared. */
export interface UsageReportStatus {
  /** Whether a report is sent once a day. */
  enabled: boolean;
  /** Where it is sent; absent while none is. */
  endpoint?: string | null;
  /** When the last one was made, whether or not it arrived. */
  attempted?: string | null;
  /** When the last one arrived. */
  sent?: string | null;
  /** Why the last attempt did not arrive. */
  failure?: string | null;
  /** The last report made, as the JSON that was sent. */
  report?: string | null;
}

/** What the installation keeps some of its data in: its database, its files or its secrets. */
export interface Integration {
  /** What it is: what keeps the database, the lambdas' files or their secrets, where the log goes, or the agent that builds apps. */
  kind: 'database' | 'files' | 'secrets' | 'log' | 'agent';
  /** What it is called, such as SQLite or PostgreSQL. */
  name: string;
  /** The assembly it is in, which names it - what a host references to use it. */
  assembly: string;
  /** Where it keeps what it keeps - never a password, a key or a connection string. */
  details: { label: string; value: string }[];
}

/** What a lambda of one tier may have, and what the tier is called, as the operator set it. */
export interface TierLimits {
  /** How large a version may be: its code and its resources together. */
  buildBytes: number;
  /** The room its data may take: its database and its workspace together. */
  dataBytes: number;
  /** How many days of its analytics its owner is shown, of the year that is kept. */
  analyticsDays: number;
  /** What the pages call the tier, as written in every language; empty for its own name. */
  label?: string | null;
  /** Daily query allowance for the built-in agent capability (`0` = disallowed, absent = unlimited). */
  agentQueriesPerDay?: number | null;
}

/** Every limit of the product, which the panel edits. */
export interface AdminLimits {
  /** Where a new lambda starts: Sandbox or Production. */
  defaultTier: string;
  sandbox: TierLimits;
  /** Never less than the sandbox's; the server refuses that. */
  production: TierLimits;
  system: TierLimits;
  /** How many versions of every lambda are kept. */
  versions: number;
  /** How many features every lambda may have open at once. */
  features: number;
  /** A sandbox lambda nobody visits or edits for this long is taken offline. */
  offlineAfterHours: number;
  /** And removed after this long. */
  removedAfterHours: number;
  showcaseImageBytes: number;
  /** Per client, across every lambda. */
  requestsPerSecond: number;
  /** Builds and changes per address and day. */
  buildsPerDay: number;
}

/** The branding as the panel reads it: what the server leaves out where there is none, as none. */
const branded = (branding: AdminBranding): AdminBranding => ({
  ...branding,
  name: branding.name ?? null,
  logo: branding.logo ?? null,
  picture: branding.picture ?? null,
  styleSheet: branding.styleSheet ?? null,
});

export const adminCalls = {
  admin: {
    list: (token: string, query: AdminQuery = {}) => {
      const params = new URLSearchParams({ page: String(query.page ?? 1) });

      for (const [name, value] of Object.entries({ ...query, uses: query.uses?.join(',') })) {
        if (name !== 'page' && value !== undefined && value !== '' && value !== 0 && value !== false) {
          params.set(name, String(value));
        }
      }

      return request<AdminListing>(`/admin/lambdas?${params}`, withToken(token));
    },

    overview: (token: string) => request<AdminOverview>('/admin/overview', withToken(token)),

    storage: (token: string) => request<AdminStorage>('/admin/storage', withToken(token)),

    measureStorage: (token: string) => request<AdminStorage>('/admin/storage/measure', withToken(token, { method: 'POST' })),

    lambda: (token: string, publicKey: string) =>
      request<AdminLambdaDetail>(`/admin/lambdas/${encodeURIComponent(publicKey)}`, withToken(token)),

    tier: (token: string, publicKey: string, tier: string) =>
      request<AdminLambdaDetail>(`/admin/lambdas/${encodeURIComponent(publicKey)}/tier`,
        withToken(token, { method: 'PUT', body: JSON.stringify({ tier }) })),

    domain: (token: string, publicKey: string, domain: string | null) =>
      request<AdminLambdaDetail>(`/admin/lambdas/${encodeURIComponent(publicKey)}/domain`,
        withToken(token, { method: 'PUT', body: JSON.stringify({ domain }) })),

    deploy: (token: string, publicKey: string, version?: number) =>
      request<DeploymentResult>(`/admin/lambdas/${encodeURIComponent(publicKey)}/deployment/start`,
        withToken(token, { method: 'POST', body: JSON.stringify({ version: version ?? null }) }), [422]),

    version: (token: string, publicKey: string, version: number) =>
      request<VersionContent>(`/admin/lambdas/${encodeURIComponent(publicKey)}/versions/${version}`, withToken(token)),

    undeploy: (token: string, publicKey: string) =>
      request<void>(`/admin/lambdas/${encodeURIComponent(publicKey)}/deployment/stop`,
        withToken(token, { method: 'POST' })),

    remove: (token: string, publicKey: string) =>
      request<void>(`/admin/lambdas/${encodeURIComponent(publicKey)}`,
        withToken(token, { method: 'DELETE' })),

    block: (token: string, publicKey: string, reason: string, addresses: string[]) =>
      request<AdminLambdaDetail>(`/admin/lambdas/${encodeURIComponent(publicKey)}/block`,
        withToken(token, { method: 'POST', body: JSON.stringify({ reason, addresses }) })),

    unblock: (token: string, publicKey: string) =>
      request<AdminLambdaDetail>(`/admin/lambdas/${encodeURIComponent(publicKey)}/block`,
        withToken(token, { method: 'DELETE' })),

    capabilities: (token: string) => request<AdminCapability[]>('/admin/capabilities', withToken(token)),

    /** Sets what tiers allow of a capability; a tier left out keeps its rule. */
    saveCapabilityRules: (token: string, id: string, rules: Record<string, CapabilityRule>) =>
      request<AdminCapability>(`/admin/capabilities/${encodeURIComponent(id)}`,
        withToken(token, { method: 'PUT', body: JSON.stringify({ rules }) })),

    capabilityRequests: (token: string, capability?: string | null) =>
      request<AdminCapabilityRequests>(`/admin/capabilities/requests${capability ? `?capability=${encodeURIComponent(capability)}` : ''}`, withToken(token)),

    decideCapability: (token: string, publicKey: string, id: string, decision: CapabilityDecision) =>
      request<AdminLambdaDetail>(`/admin/lambdas/${encodeURIComponent(publicKey)}/capabilities/${encodeURIComponent(id)}`,
        withToken(token, { method: 'PUT', body: JSON.stringify({ ...decision, note: decision.note?.trim() || null }) })),

    /** Gives a lambda's data other room than its tier does; null gives it its tier's again. */
    changeDataLimit: (token: string, publicKey: string, bytes: number | null) =>
      request<AdminLambdaDetail>(`/admin/lambdas/${encodeURIComponent(publicKey)}/data-limit`,
        withToken(token, { method: 'PUT', body: JSON.stringify({ bytes }) })),

    /** Gives a lambda its own daily agent query allowance; null gives it its tier's again. */
    changeAgentLimit: (token: string, publicKey: string, queriesPerDay: number | null) =>
      request<AdminLambdaDetail>(`/admin/lambdas/${encodeURIComponent(publicKey)}/agent-limit`,
        withToken(token, { method: 'PUT', body: JSON.stringify({ queriesPerDay }) })),

    blocks: (token: string) => request<AddressBlockListing>('/admin/blocks', withToken(token)),

    removeBlock: (token: string, id: number) =>
      request<void>(`/admin/blocks/${id}`, withToken(token, { method: 'DELETE' })),

    problems: (token: string, query: ProblemQuery = {}) => {
      const params = new URLSearchParams({ page: String(query.page ?? 1) });

      for (const [name, value] of Object.entries({ state: query.state, kind: query.kind, lambda: query.lambda })) {
        if (value) {
          params.set(name, value);
        }
      }

      return request<AdminProblemPage>(`/admin/problems?${params}`, withToken(token));
    },

    problem: (token: string, id: number) => request<AdminProblem>(`/admin/problems/${id}`, withToken(token)),

    dismissProblem: (token: string, id: number, note?: string) =>
      request<AdminProblem>(`/admin/problems/${id}/dismiss`, withToken(token, { method: 'POST', body: JSON.stringify({ note: note || null }) })),

    resolveProblem: (token: string, id: number, note?: string) =>
      request<AdminProblem>(`/admin/problems/${id}/resolve`, withToken(token, { method: 'POST', body: JSON.stringify({ note: note || null }) })),

    settings: (token: string) => request<AdminSettings>('/admin/settings', withToken(token)),

    saveSettings: (token: string, change: AdminSettingsChange) =>
      request<AdminSettings>('/admin/settings', withToken(token, { method: 'PUT', body: JSON.stringify(change) })),

    /** Whether the build agent builds and changes apps here, and on which models and efforts. */
    agent: (token: string) => request<AdminAgentSettings>('/admin/agent', withToken(token)),

    saveAgent: (token: string, change: AdminAgentChange) =>
      request<AdminAgentSettings>('/admin/agent', withToken(token, { method: 'PUT', body: JSON.stringify(change) })),
    /** The newest runs of the agent, for looking into one that went wrong. */
    agentRuns: (token: string, take = 20) => request<AdminAgentRun[]>(`/admin/agent/runs?take=${take}`, withToken(token)),
    /** Runs and their time by option, over the days asked for. */
    agentUsage: (token: string, days = 30) => request<AgentUsage>(`/admin/agent/usage?days=${days}`, withToken(token)),

    limits: (token: string) => request<AdminLimits>('/admin/limits', withToken(token)),

    saveLimits: (token: string, limits: AdminLimits) =>
      request<AdminLimits>('/admin/limits', withToken(token, { method: 'PUT', body: JSON.stringify(limits) })),

    usageReport: (token: string) => request<UsageReportStatus>('/admin/usage-report', withToken(token)),

    quietHours: (token: string) => request<TypicalDay>('/admin/quiet-hours', withToken(token)),

    optimization: (token: string) => request<OptimizationOverview>('/admin/optimization', withToken(token)),

    integrations: (token: string) => request<Integration[]>('/admin/integrations', withToken(token)),

    branding: (token: string) => request<AdminBranding>('/admin/branding', withToken(token)).then(branded),

    rename: (token: string, name: string | null) =>
      request<AdminBranding>('/admin/branding', withToken(token, { method: 'PUT', body: JSON.stringify({ name }) })).then(branded),

    /** The picture as it is: the server tells what it is from its content. */
    uploadLogo: (token: string, logo: Blob) =>
      request<AdminBranding>('/admin/branding/logo', withToken(token, {
        method: 'PUT',
        body: logo,
        headers: { 'Content-Type': logo.type || 'application/octet-stream' },
      })).then(branded),

    removeLogo: (token: string) => request<void>('/admin/branding/logo', withToken(token, { method: 'DELETE' })),

    resetBranding: (token: string) => request<void>('/admin/branding', withToken(token, { method: 'DELETE' })),

    /** What colours and fonts would come to, changing nothing. */
    previewBranding: (token: string, accent: string | null, second: string | null, text: string[], headings: string[]) =>
      request<BrandPreview>(
        `/admin/branding/preview?${new URLSearchParams({
          ...(accent && { accent }),
          ...(second && { second }),
          ...(text.length > 0 && { text: text.join(',') }),
          ...(headings.length > 0 && { headings: headings.join(',') }),
        })}`,
        withToken(token),
      ),

    saveColors: (token: string, accent: string | null, second: string | null) =>
      request<AdminBranding>('/admin/branding/colors', withToken(token, { method: 'PUT', body: JSON.stringify({ accent, second }) })).then(branded),

    /** The fonts, by the names of the shared files they are made of. */
    saveFonts: (token: string, text: string[], headings: string[]) =>
      request<AdminBranding>('/admin/branding/fonts', withToken(token, { method: 'PUT', body: JSON.stringify({ text, headings }) })).then(branded),

    sharedFiles: (token: string) => request<SharedFiles>('/admin/shared', withToken(token)),

    /** The file as it is, in place of the one of that name. */
    shareFile: (token: string, name: string, file: Blob) =>
      request<SharedFile>(`/admin/shared/${encodeURIComponent(name)}`, withToken(token, {
        method: 'PUT',
        body: file,
        headers: { 'Content-Type': file.type || 'application/octet-stream' },
      })),

    deleteSharedFile: (token: string, name: string) =>
      request<void>(`/admin/shared/${encodeURIComponent(name)}`, withToken(token, { method: 'DELETE' })),

    guide: (token: string) =>
      request<AdminGuide>('/admin/guide', withToken(token)).then((read) => ({ ...read, section: read.section ?? null })),

    /** Answers with the section alone: the guide around it is read again. */
    saveGuide: (token: string, title: string, text: string) =>
      request<AdminGuideSection>('/admin/guide', withToken(token, { method: 'PUT', body: JSON.stringify({ title, text }) })),

    removeGuide: (token: string) => request<void>('/admin/guide', withToken(token, { method: 'DELETE' })),
  },
};
