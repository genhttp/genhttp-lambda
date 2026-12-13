import type { EditorMessages } from '../en';

export const clone: EditorMessages['clone'] = {
  button: '클론',
  title: 'Git으로 클론하기',
  intro:
    '로컬에서 내 에디터나 코딩 에이전트로 이 람다를 작업해 보세요. main의 모든 커밋은 버전이 되고, 모든 브랜치는 초안이 돼요.',
  keyWarning: '이 주소에는 에디터 키가 들어 있어요. 이 키가 있으면 누구나 앱을 변경할 수 있어요.',
  keyDraft: (branch) => <>이 초안의 브랜치: {branch}. 이 주소에는 에디터 키가 들어 있으니 외부에 공개하지 마세요.</>,
  readOnly: '데모는 읽기 전용이에요. 클론해서 살펴볼 수는 있지만, 푸시는 거부돼요.',
  copy: '복사',
  copied: '복사됨',
};
