import type { EditorMessages } from '../en';

export const clone: EditorMessages['clone'] = {
  button: 'Klonen',
  title: 'Klonen met Git',
  intro:
    'Werk lokaal aan deze lambda met je eigen editor of coding agent. Elke commit op main wordt een versie en elke branch wordt een concept.',
  keyWarning: 'Het adres bevat je editorsleutel: iedereen die het heeft, kan je app aanpassen.',
  keyDraft: (branch) => <>Dit concept is branch {branch}. Het adres bevat je editorsleutel: houd het privé.</>,
  readOnly: 'Demo’s zijn alleen-lezen: kloon een demo om hem te bekijken, pushen wordt geweigerd.',
  copy: 'Kopiëren',
  copied: 'Gekopieerd',
};
