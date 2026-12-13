import type { EditorMessages } from '../en';

export const clone: EditorMessages['clone'] = {
  button: 'Clonar',
  title: 'Clonar com Git',
  intro:
    'Trabalha nesta lambda localmente com o teu próprio editor ou agente de programação. Cada commit em main torna-se uma versão e cada ramo torna-se um rascunho.',
  keyWarning: 'O endereço contém a tua chave de edição: quem a tiver pode alterar a tua app.',
  keyDraft: (branch) => <>Este rascunho é o ramo {branch}. O endereço contém a tua chave de edição: mantém-no privado.</>,
  readOnly: 'As demos são só de leitura: clona uma para a explorar; não é possível fazer push.',
  copy: 'Copiar',
  copied: 'Copiado',
};
