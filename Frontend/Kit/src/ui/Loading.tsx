import type { ReactNode } from 'react';

import { IconSpinner } from '../components/Icons';

/**
 * While something is read: a spinner and what is being read - the one way
 * every page of the editor and the panel says it is waiting.
 *
 * It shows only once the wait is long enough to notice (see `.loading` in
 * index.css): an answer that comes quickly replaces it before it was drawn,
 * so a fast connection sees the page arrive rather than a flash of waiting.
 * Done in CSS rather than with a timer, so nothing is left to clean up and
 * a server-rendered page shows the same.
 */
export function Loading({ children, className = '', small = false }: {
  /** What is being read, said as "Loading …" or "Reading …". */
  children?: ReactNode;
  /** Where it sits: padding, centring. */
  className?: string;
  /** In a list or a narrow column, in the size of the text beside it. */
  small?: boolean;
}) {
  return (
    <div role="status" className={`loading flex items-center gap-2 text-slate-500 ${small ? 'text-[13px]' : 'text-sm'} ${className}`}>
      <IconSpinner className={small ? 'h-3.5 w-3.5' : 'h-4 w-4'} />
      {children}
    </div>
  );
}
