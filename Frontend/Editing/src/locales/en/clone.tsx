import type { ReactNode } from 'react';

type Node = ReactNode;

/**
 * Cloning a lambda with git, offered in the full view only - on its overview
 * and beside its code. Said in git's words where they are git's (clone,
 * commit, main, branch), and in the editor's for what the platform makes of
 * them: a version, a draft, putting it online.
 */
export const clone = {
  button: 'Clone',
  title: 'Clone with Git',
  intro:
    'Work on this lambda locally with your own editor or coding agent. Every commit on main becomes a version, and every branch becomes a draft.',
  /** Under the address, which holds the editor key. */
  keyWarning: 'The address holds your editor key: anyone who has it can change your app.',
  /** The same under the address of a draft's code, with the branch the draft is in the clone. */
  keyDraft: (branch: Node) => <>This draft is branch {branch}. The address holds your editor key: keep it private.</>,
  readOnly: 'Demos are read-only: clone one to explore it, pushing is refused.',
  copy: 'Copy',
  copied: 'Copied',
};
