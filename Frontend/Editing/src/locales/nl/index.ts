import type { EditorMessages } from '../en';
import { analytics } from './analytics';
import { change } from './change';
import { clone } from './clone';
import { code } from './code';
import { capabilities } from './capabilities';
import { context } from './context';
import { data } from './data';
import { deployments } from './deployments';
import { domain } from './domain';
import { features } from './features';
import { files } from './files';
import { frame } from './frame';
import { logs } from './logs';
import { openSource } from './openSource';
import { shared } from './shared';
import { showcase } from './showcase';
import { simple } from './simple';
import { summary } from './summary';
import { tabs } from './tabs';
import { versions } from './versions';

/** De teksten van de editor in het Nederlands. */
export const editor: EditorMessages = {
  shared,
  frame,
  simple,
  change,
  summary,
  files,
  context,
  data,
  features,
  versions,
  deployments,
  analytics,
  logs,
  showcase,
  openSource,
  domain,
  capabilities,
  code,
  clone,
  tabs,
};
