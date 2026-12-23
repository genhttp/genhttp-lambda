/**
 * The assistant of the panel: the conversations of the operator with the
 * agent of the installation, how a message is getting on, and the files it
 * comes with or gets back - every call behind the operator's token.
 */

import { isOver, type AgentStep, type AttachmentPolicy, type RunFile, type RunWait } from './agent';
import { ApiError, base, followWithToken, request, withToken } from './client';

/** What the assistant takes and does, as its agent system says. */
export interface AssistantOffer {
  /** The longest message it takes, in characters. */
  longestMessage: number;
  /** The files a message may come with; absent where the agent takes none. */
  attachments?: AttachmentPolicy | null;
  returnsFiles: boolean;
  /** Whether a run may end with a question, which the next message answers. */
  asks: boolean;
}

/** What a run changed of one lambda, by the platform's records rather than by what the assistant said. */
export interface AssistantChange {
  /** By its public key. */
  lambda: string;
  created: boolean;
  /** The newest version it saved. */
  saved?: number | null;
  /** The version it put online last. */
  online?: number | null;
  /** The drafts it wrote and left open, by name. */
  drafts: string[];
  /** What else it switched on, or - `requested:` before it - asked for: a capability by its id, analytics, source, showcase, view or files. */
  settings: string[];
}

/** One message to the assistant, and what came of it. */
export interface AssistantRun {
  id: string;
  state: 'queued' | 'running' | 'done' | 'failed' | 'cancelled';
  prompt: string;
  created: string;
  /** What it did, the newest last - of a long run the most recent ones. */
  steps: AgentStep[];
  /** How many steps before those are left out. */
  earlier: number;
  changes: AssistantChange[];
  /** What it answered, in Markdown - or asked. */
  reply?: string | null;
  asked: boolean;
  reason?: 'timeout' | 'turns' | 'unauthorised' | 'lost' | 'cancelled' | 'failed' | null;
  /** What went wrong, in the words of whatever it went wrong in. */
  detail?: string | null;
  wait?: RunWait | null;
  /** How long it worked so far. */
  seconds: number;
  /** How long it may work, in seconds; absent without a limit. */
  timeLimit?: number | null;
  options?: Record<string, string> | null;
  attachments?: RunFile[] | null;
  files?: RunFile[] | null;
}

export interface AssistantConversation {
  id: string;
  /** Its messages, the oldest first. */
  runs: AssistantRun[];
}

export interface AssistantConversationListing {
  id: string;
  /** What it began with, cut to a line. */
  title: string;
  messages: number;
  updated: string;
  state: AssistantRun['state'];
  /** Whether it waits for an answer. */
  asked: boolean;
}

/** What the assistant is asked: no prompt tries again what stopped before it was done. */
export interface AssistantMessage {
  prompt?: string;
  attachments?: string[];
}

interface AssistantStarted {
  conversation: string;
  run: AssistantRun;
}

const at = '/admin/assistant';

export const assistantCalls = {
  assistant: {
    /** What it takes; refused with 404 where the installation has no assistant. */
    offer: (token: string) => request<AssistantOffer>(at, withToken(token)),

    /** The conversations the platform still keeps, the one written in last first. */
    list: (token: string) => request<AssistantConversationListing[]>(`${at}/conversations?take=50`, withToken(token)),

    read: (token: string, conversation: string) => request<AssistantConversation>(`${at}/conversations/${conversation}`, withToken(token)),

    /** Sends a message: the next of a conversation, or the first of a new one. */
    ask: (token: string, message: AssistantMessage, conversation?: string) =>
      request<AssistantStarted>(conversation ? `${at}/conversations/${conversation}` : `${at}/conversations`,
        withToken(token, { method: 'POST', body: JSON.stringify(message) })),

    stop: (token: string, conversation: string) =>
      request<AssistantRun>(`${at}/conversations/${conversation}/stop`, withToken(token, { method: 'POST' })),

    /** Pushes the last run of a conversation each time it changes, until it has ended. */
    follow: (token: string, conversation: string, take: (run: AssistantRun) => void, gone: () => void) =>
      followWithToken<AssistantRun>(token, `${at}/conversations/${conversation}/events`, 'progress', take, (run) => isOver(run.state), gone),

    /** Keeps a file for the next message, as the kind of file the page took it for. */
    upload: (token: string, file: File, type: string) =>
      request<RunFile>(`${at}/files?name=${encodeURIComponent(file.name)}&type=${encodeURIComponent(type)}`,
        withToken(token, { method: 'POST', body: file, headers: { 'Content-Type': type } })),

    /** A file of a conversation. A link could not open it: a link carries no token. */
    file: async (token: string, id: string): Promise<Blob> => {
      let response: Response;

      try {
        response = await fetch(`${base}${at}/files/${id}`, withToken(token));
      } catch {
        throw new ApiError(0, 'The server could not be reached.');
      }

      if (!response.ok) {
        throw new ApiError(response.status, response.status === 404 ? 'This file is not kept any more.' : `The server responded with ${response.status}.`);
      }

      return response.blob();
    },
  },
};
