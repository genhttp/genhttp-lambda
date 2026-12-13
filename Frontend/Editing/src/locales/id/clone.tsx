import type { EditorMessages } from '../en';

export const clone: EditorMessages['clone'] = {
  button: 'Kloning',
  title: 'Kloning dengan Git',
  intro:
    'Kerjakan lambda ini secara lokal dengan editor atau agen coding Anda sendiri. Setiap commit di main menjadi sebuah versi, dan setiap branch menjadi sebuah draf.',
  keyWarning: 'Alamat ini berisi kunci editor Anda: siapa pun yang memilikinya dapat mengubah aplikasi Anda.',
  keyDraft: (branch) => <>Draf ini adalah branch {branch}. Alamat ini berisi kunci editor Anda: jaga agar tetap pribadi.</>,
  readOnly: 'Demo bersifat hanya baca: kloning satu demo untuk mempelajarinya, push akan ditolak.',
  copy: 'Salin',
  copied: 'Tersalin',
};
