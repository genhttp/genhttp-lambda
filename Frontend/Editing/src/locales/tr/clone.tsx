import type { EditorMessages } from '../en';

export const clone: EditorMessages['clone'] = {
  button: 'Klonla',
  title: 'Git ile klonla',
  intro:
    'Bu lambda üzerinde kendi editörünüz veya kodlama ajanınızla yerel olarak çalışın. main üzerindeki her commit bir sürüme, her dal ise bir taslağa dönüşür.',
  keyWarning: 'Adres editör anahtarınızı içerir: ona sahip olan herkes uygulamanızı değiştirebilir.',
  keyDraft: (branch) => <>Bu taslak şu daldadır: {branch}. Adres editör anahtarınızı içerir: gizli tutun.</>,
  readOnly: 'Demolar salt okunurdur: incelemek için birini klonlayın, push etmek reddedilir.',
  copy: 'Kopyala',
  copied: 'Kopyalandı',
};
