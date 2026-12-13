import type { EditorMessages } from '../en';

export const clone: EditorMessages['clone'] = {
  button: 'Clona',
  title: 'Clona con Git',
  intro:
    'Lavora su questa lambda in locale con il tuo editor o agente di programmazione. Ogni commit su main diventa una versione e ogni branch diventa una bozza.',
  keyWarning: 'L’indirizzo contiene la tua chiave di modifica: chiunque la abbia può modificare la tua app.',
  keyDraft: (branch) => <>Questa bozza è il branch {branch}. L’indirizzo contiene la tua chiave di modifica: tienilo riservato.</>,
  readOnly: 'Le demo sono in sola lettura: clonane una per esplorarla, il push viene rifiutato.',
  copy: 'Copia',
  copied: 'Copiato',
};
