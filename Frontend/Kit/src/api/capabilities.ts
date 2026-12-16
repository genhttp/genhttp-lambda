/**
 * What a lambda may use beyond its code: its data - the database, the
 * workspace, the secrets - connecting to other servers, and whatever the
 * installation adds. Each tier allows each one, lets its owner ask the
 * operator, or does not offer it; the operator may decide otherwise for a
 * single lambda. One that keeps data is switched on before it is used, and
 * switching it off deletes what it held.
 */

import { request, scope } from './client';
import type { DataStore } from './data';

/** What a tier allows of a capability while nothing was decided about a lambda. */
export type CapabilityRule = 'Allow' | 'Ask' | 'Deny';

/**
 * Where a capability stands for one lambda: it may use it and has it
 * (`Active`), may once it is switched on (`Available`), may ask the operator
 * (`Requestable`), asked and waits (`Pending`), was declined (`Denied`), or
 * its tier does not offer it (`Unavailable`).
 */
export type CapabilityState = 'Active' | 'Available' | 'Requestable' | 'Pending' | 'Denied' | 'Unavailable';

/** What was decided about a lambda's capability; absent while nothing was. */
export type CapabilityStatus = 'Requested' | 'Allowed' | 'Declined';

/** A capability as the installation offers it. */
export interface Capability {
  id: string;
  name: string;
  summary: string;
  /** Its name and summary for an owner who does not write code, where they differ. */
  simpleName?: string | null;
  simpleSummary?: string | null;
  /** What to say asking for it. */
  requestHint?: string | null;
  /** Whether it is one of the platform's own, rather than one the installation adds. */
  builtIn: boolean;
  /** Whether it keeps data, and is switched on and off. */
  stateful: boolean;
  enabledByDefault?: boolean | null;
  /** What each tier whose lambdas have owners allows of it, by tier. */
  tiers: Record<string, CapabilityRule>;
  /** What it offers and how a lambda uses it, in Markdown - where one capability was read. */
  guide?: string | null;
}

/** Daily query allowance and current UTC-day usage for a quota-governed capability. */
export interface CapabilityQuota {
  used: number;
  limit?: number | null;
  resetsAt: string;
  own: boolean;
}

/** Provider disclosure explaining which agent system backs a capability and where task data is sent. */
export interface CapabilityDisclosure {
  agent: string;
  vendor?: string | null;
  destinations: { name: string; address: string; what: string }[];
}

/** Where a capability stands for one lambda, or for a draft of it. */
export interface LambdaCapability {
  id: string;
  name: string;
  summary: string;
  simpleName?: string | null;
  simpleSummary?: string | null;
  builtIn: boolean;
  state: CapabilityState;
  rule: CapabilityRule;
  stateful: boolean;
  /** Whether it is switched on, for one that keeps data. */
  on?: boolean | null;
  /** What it holds, for one that keeps data - the draft's copy, given a draft. */
  data?: DataStore | null;
  status?: CapabilityStatus | null;
  changed?: string | null;
  /** What the owner said it is for, asking. */
  purpose?: string | null;
  /** What the operator said deciding it. */
  note?: string | null;
  /** Where it is `Unavailable`: the tiers that have it or may ask for it. */
  offeredIn: string[];
  requestHint?: string | null;
  /** Whether the code uses it - the newest version's, or the draft's. */
  uses?: boolean | null;
  /** What the lambda's code chooses of what it reaches through it - "which servers it connects to …" - whatever its request said. */
  chooses?: string | null;
  /** Today's UTC daily quota usage and allowance, for quota-governed capabilities. */
  quota?: CapabilityQuota | null;
  /** Provider disclosure showing which agent system backs this capability and where task data is sent. */
  disclosure?: CapabilityDisclosure | null;
}

const capability = (privateKey: string, id: string) => `/lambdas/${privateKey}/capabilities/${encodeURIComponent(id)}`;

export const capabilityCalls = {
  /** Every capability some tier offers. */
  capabilities: () => request<Capability[]>('/capabilities'),

  /** One capability, with what it offers and how it is used. */
  capability: (id: string) => request<Capability>(`/capabilities/${encodeURIComponent(id)}`),

  /** Where each capability stands for a lambda - or, given a draft, for the draft. */
  lambdaCapabilities: (privateKey: string, feature?: string | null) =>
    request<LambdaCapability[]>(`${scope(privateKey, feature)}/capabilities`),

  /** Switches a capability that keeps data on. */
  enableCapability: (privateKey: string, id: string) => request<LambdaCapability>(capability(privateKey, id), { method: 'PUT' }),

  /** Switches a capability that keeps data off, deleting everything it held. */
  disableCapability: (privateKey: string, id: string) => request<LambdaCapability>(capability(privateKey, id), { method: 'DELETE' }),

  /** Asks the operator for a capability, saying what it is for. */
  requestCapability: (privateKey: string, id: string, purpose: string) =>
    request<LambdaCapability>(`${capability(privateKey, id)}/request`, { method: 'PUT', body: JSON.stringify({ purpose }) }),

  /** Takes a request back, or gives up what was allowed. */
  withdrawCapability: (privateKey: string, id: string) =>
    request<LambdaCapability>(`${capability(privateKey, id)}/request`, { method: 'DELETE' }),
};
