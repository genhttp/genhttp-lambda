import type { EditorMessages } from '../en';

export const clone: EditorMessages['clone'] = {
  button: 'Clonar',
  title: 'Clonar com Git',
  intro:
    'Trabalhe nesta lambda localmente com seu próprio editor ou agente de código. Cada commit na main vira uma versão, e cada branch vira um rascunho.',
  keyWarning: 'O endereço contém sua chave de edição: qualquer pessoa com ele pode alterar seu app.',
  keyDraft: (branch) => <>Este rascunho é o branch {branch}. O endereço contém sua chave de edição: mantenha-o em sigilo.</>,
  readOnly: 'As demos são somente leitura: clone uma para explorá-la, o push é recusado.',
  copy: 'Copiar',
  copied: 'Copiado',
};
