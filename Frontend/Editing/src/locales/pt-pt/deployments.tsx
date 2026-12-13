import type { EditorMessages } from '../en';

export const deployments: EditorMessages['deployments'] = {
  hint: (until) =>
    `Os deploys mantêm-se online enquanto estiverem ativos${until ? ` (atualmente até ${until} sem tráfego)` : ''}. Qualquer visita ou novo deploy reinicia este temporizador.`,
  takeOffline: 'Pôr offline',
  readFailed: 'Não foi possível carregar o histórico de deploys.',
  reading: 'A carregar o histórico de deploys…',
  none: 'Ainda não há deploys.',
  noDescription: 'Sem descrição',
  version: (version) => `v${version}`,
  versionTitle: (version) => `Versão ${version}`,
  columns: {
    version: 'Versão',
    change: 'Alteração',
    deployed: 'Deploy feito',
    online: 'Online durante',
    state: 'Estado',
  },
  deployed: (when, by) => `Deploy feito a ${when} (${by})`,
  duration: 'Tempo online',
  online: 'online',
  short: {
    replaced: 'substituído',
    stopped: 'posto offline',
    expired: 'expirou',
    admin: 'parado pelo operador',
    ended: 'terminado',
  },
  putBack: (version) => `Restaurar versão ${version}`,
  timeline: 'Versões ativas nos últimos 7 dias',
  block: (version, from, to) => `Versão ${version}, de ${from} a ${to ?? 'agora'}`,
  weekAgo: 'há 7 dias',
  now: 'agora',
};
