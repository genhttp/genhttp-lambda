import type { EditorMessages } from '../en';

export const clone: EditorMessages['clone'] = {
  button: 'Sklonuj',
  title: 'Sklonuj przez Git',
  intro:
    'Pracuj nad tą lambdą lokalnie we własnym edytorze lub z własnym agentem kodującym. Każdy commit na main staje się wersją, a każda gałąź – szkicem.',
  keyWarning: 'Ten adres URL zawiera twój klucz edytora: każdy, kto go ma, może zmienić twoją aplikację.',
  keyDraft: (branch) => <>Ten szkic to gałąź {branch}. Ten adres URL zawiera twój klucz edytora: zachowaj go dla siebie.</>,
  readOnly: 'Dema są tylko do odczytu: sklonuj demo, żeby je przejrzeć, a wypchnięcie zmian zostanie odrzucone.',
  copy: 'Kopiuj',
  copied: 'Skopiowano',
};
