import type { EditorMessages } from '../en';

export const clone: EditorMessages['clone'] = {
  button: 'Clonar',
  title: 'Clonar con Git',
  intro:
    'Trabaja en esta lambda en local con tu propio editor o agente de programación. Cada commit en main se convierte en una versión y cada rama, en un borrador.',
  keyWarning: 'La dirección contiene tu clave de edición: cualquiera que la tenga puede cambiar tu app.',
  keyDraft: (branch) => <>Este borrador es la rama {branch}. La dirección contiene tu clave de edición: mantenla en privado.</>,
  readOnly: 'Las demos son de solo lectura: clona una para explorarla; no se admite hacer push.',
  copy: 'Copiar',
  copied: 'Copiado',
};
