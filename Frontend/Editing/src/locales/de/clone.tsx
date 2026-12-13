import type { EditorMessages } from '../en';

export const clone: EditorMessages['clone'] = {
  button: 'Klonen',
  title: 'Mit Git klonen',
  intro:
    'Arbeiten Sie lokal mit Ihrem eigenen Editor oder Coding-Agent an diesem Lambda. Jeder Commit auf main wird zu einer Version, jeder Branch zu einem Entwurf.',
  keyWarning: 'Die Adresse enthält Ihren Editor-Schlüssel: Wer sie kennt, kann Ihre App ändern.',
  keyDraft: (branch) => <>Dieser Entwurf ist der Branch {branch}. Die Adresse enthält Ihren Editor-Schlüssel: Halten Sie sie vertraulich.</>,
  readOnly: 'Demos sind schreibgeschützt: Klonen Sie eine Demo, um sie zu erkunden – pushen wird abgelehnt.',
  copy: 'Kopieren',
  copied: 'Kopiert',
};
