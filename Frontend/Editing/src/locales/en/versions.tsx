
export const versions = {
  hint: (limit: number) =>
    `Each version is an immutable snapshot of your code and resources, along with what was requested and changed. Compare any two versions or roll back anytime. Older versions beyond ${limit} are pruned automatically, except the one currently online.`,
  none: 'No versions yet.',
  noDescription: 'No description',
  online: 'online',
  putOnline: 'Deploy this version',
  rollBackTitle: 'Restore this earlier version',
  deploy: 'Deploy',
  rollBack: 'Roll back',
  readFailed: 'Could not load this version.',
  comparing: 'Comparing…',
  unchanged: 'No differences from the previous version.',
  first: 'Initial version.',
  status: { added: 'added', removed: 'removed', changed: 'changed', same: 'unchanged' } as Record<string, string>,
  /** What the changed files are to the version, as headings over a list of them that holds more than one kind. */
  groups: {
    code: 'Code',
    resources: 'Resources',
  },
  /** Opens the version in the code section, to read it or to change it from there. */
  files: 'Browse files',
  docs: 'Read documentation',
  feature: 'Create draft from here',
  featureTitle: 'Test changes on a copy of this version without affecting what’s online',
  /** Over what was asked for a version, in the words of whoever asked. */
  asked: 'What was asked',
  /** Opens the comparison of a version with the one before it. */
  compare: (previous: number) => `Compare with version ${previous}`,
  /** The comparison of two versions. */
  allVersions: 'All versions',
  versionLabel: (version: number, online: boolean) => `Version ${version}${online ? ', online' : ''}`,
  fromLabel: 'Compare version',
  toLabel: 'With version',
  swap: 'Swap the two versions',
  filesChanged: (files: number) => (files === 1 ? '1 file changed' : `${files} files changed`),
  changedFiles: 'Changed files',
  sameVersion: 'The same version on both sides. Pick another one to compare it with.',
  noDifference: 'The two versions have the same files.',
  binary: 'Binary file cannot be compared line by line.',
  tooLarge: 'File is too large to diff line by line.',
};
