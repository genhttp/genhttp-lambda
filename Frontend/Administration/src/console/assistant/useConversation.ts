import { useCallback, useEffect, useRef, useState } from 'react';

import { api, ApiError, isOver, type AssistantConversation, type AssistantRun } from '@genhttp-lambda/kit/api';
import { turnedAway } from './refusal';

/** How long to wait before reading again after the first failure, and at most: doubled on every one. */
const PATIENCE = [2_000, 30_000];

export interface Followed {
  conversation: AssistantConversation | null;
  /** When the last run was read or pushed, to count its seconds on from. */
  received: number;
  /** It is not kept any more, or never was. */
  gone: boolean;
  /** It could not be read; it is asked again by itself. */
  unreadable: boolean;
  /** Takes in a run the page was just answered with - one sent, or stopped. */
  take: (run: AssistantRun) => void;
}

/**
 * One conversation as it is now, whoever writes in it: read as the page opens
 * and whenever it is looked at again, and pushed while the assistant is at
 * work. Everything about it is the platform's, so it goes on where it was in
 * another browser, after a reload, and across a restart of the server.
 */
export function useConversation(token: string, id: string | undefined, deny: () => void): Followed {
  const [conversation, setConversation] = useState<AssistantConversation | null>(null);
  const [received, setReceived] = useState(() => Date.now());
  const [gone, setGone] = useState(false);
  const [unreadable, setUnreadable] = useState(false);

  /** Bumped to read and follow again: a message was sent, or the assistant stopped. */
  const [round, setRound] = useState(0);

  const refused = useRef(deny);
  refused.current = deny;

  const put = useCallback((run: AssistantRun) => {
    setReceived(Date.now());
    setConversation((was) => {
      if (!was) return was;

      const known = was.runs.some((r) => r.id === run.id);

      return { ...was, runs: known ? was.runs.map((r) => (r.id === run.id ? run : r)) : [...was.runs, run] };
    });
  }, []);

  useEffect(() => {
    if (!id) {
      setConversation(null);
      setGone(false);
      setUnreadable(false);
      return;
    }

    let alive = true;
    let timer: number | undefined;
    let close: (() => void) | undefined;
    let wait = PATIENCE[0];

    const later = () => {
      if (!alive) return;

      window.clearTimeout(timer);
      timer = window.setTimeout(start, wait);
      wait = Math.min(wait * 2, PATIENCE[1]);
    };

    const start = async () => {
      try {
        const read = await api.assistant.read(token, id);

        if (!alive) return;

        setConversation(read);
        setReceived(Date.now());
        setGone(false);
        setUnreadable(false);

        close?.();

        if (!isOver(read.runs.at(-1)?.state)) {
          close = api.assistant.follow(token, id, (run) => {
            if (alive) {
              // the push works, so the next break is a first one again
              wait = PATIENCE[0];
              put(run);
            }
          }, later);
        }
      } catch (error) {
        if (!alive) return;

        if (turnedAway(error)) {
          refused.current();
        } else if (error instanceof ApiError && error.status === 404) {
          setGone(true);
        } else {
          setUnreadable(true);
          later();
        }
      }
    };

    const onLook = () => {
      if (document.visibilityState === 'visible') void start();
    };

    void start();
    document.addEventListener('visibilitychange', onLook);

    return () => {
      alive = false;
      window.clearTimeout(timer);
      close?.();
      document.removeEventListener('visibilitychange', onLook);
    };
  }, [token, id, round, put]);

  const take = useCallback((run: AssistantRun) => {
    put(run);
    setRound((n) => n + 1);
  }, [put]);

  return { conversation, received, gone, unreadable, take };
}
