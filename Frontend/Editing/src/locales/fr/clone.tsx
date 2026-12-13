import type { EditorMessages } from '../en';

export const clone: EditorMessages['clone'] = {
  button: 'Cloner',
  title: 'Cloner avec Git',
  intro:
    'Travaillez sur cette lambda en local avec votre propre éditeur ou agent de code. Chaque commit sur main devient une version et chaque branche devient un brouillon.',
  keyWarning:
    'Cette adresse contient votre clé d’édition : toute personne qui la possède peut modifier votre application.',
  keyDraft: (branch) => <>Ce brouillon correspond à la branche {branch}. Cette adresse contient votre clé d’édition : gardez-la privée.</>,
  readOnly:
    'Les démos sont en lecture seule : clonez-en une pour l’explorer, le push est refusé.',
  copy: 'Copier',
  copied: 'Copié',
};
