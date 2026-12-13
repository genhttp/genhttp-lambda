import type { EditorMessages } from '../en';

export const clone: EditorMessages['clone'] = {
  button: 'クローン',
  title: 'Gitでクローンする',
  intro:
    '普段お使いのエディターやコーディングエージェントで、このlambdaをローカルで開発できます。mainへの各コミットがバージョンになり、各ブランチが下書きになります。',
  keyWarning: 'このアドレスには編集用キーが含まれています。URLを知っている人は誰でもアプリを変更できます。',
  keyDraft: (branch) => <>この下書きはブランチ{branch}です。このアドレスには編集用キーが含まれているため、外部に共有しないでください。</>,
  readOnly: 'デモは読み取り専用です。クローンして内容を確認できますが、プッシュは拒否されます。',
  copy: 'コピー',
  copied: 'コピーしました',
};
