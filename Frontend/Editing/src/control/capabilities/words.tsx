import type { ReactNode } from 'react';

import type { LambdaCapability } from '@genhttp-lambda/kit/api';
import { IconDatabase, IconFolder, IconGlobe, IconKey, IconLayers, IconSpark } from '@genhttp-lambda/kit/components/Icons';
import { useEditorT } from '../../i18n';
import { DATA_KINDS } from '../context';
import { useKindName } from '../DataTab';

/** How a capability is drawn wherever it is named; one the site adds has the same mark as any other. */
const ICONS: Record<string, (props: { className?: string }) => ReactNode> = {
  database: IconDatabase,
  workspace: IconFolder,
  secrets: IconKey,
  connectivity: IconGlobe,
  agent: IconSpark,
};

export function CapabilityIcon({ id, className }: { id: string; className?: string }) {
  const Icon = ICONS[id] ?? IconLayers;

  return <Icon className={className} />;
}

/** What a capability is called and is, in the words of a view. */
export interface CapabilityWords {
  name: string;
  summary: string;
  /** What to say asking for it. */
  hint: string | null;
}

/**
 * The words for a capability: the editor's own for the platform's - in every
 * language, and plainer in the simple view - and, for one the site adds, its
 * own name and summary as its host wrote them, which nothing translates.
 *
 * A kind of data is named as its section is, so the row and the section it
 * opens never disagree.
 */
export function useCapabilityWords() {
  const said = useEditorT().capabilities;
  const kindName = useKindName();

  return (capability: Pick<LambdaCapability, 'id' | 'name' | 'summary' | 'simpleName' | 'simpleSummary' | 'requestHint' | 'builtIn'>,
          simple: boolean): CapabilityWords => {
    const own = capability.builtIn ? said.builtIn[capability.id] : undefined;

    if (own) {
      const kind = DATA_KINDS.find((k) => k === capability.id);
      const name = kind ? kindName(kind, simple) : (simple ? own.simpleName : own.name) ?? capability.name;

      return simple
        ? { name, summary: own.simpleSummary, hint: own.requestHint }
        : { name, summary: own.summary, hint: own.requestHint };
    }

    return simple
      ? { name: capability.simpleName ?? capability.name, summary: capability.simpleSummary ?? capability.summary, hint: capability.requestHint ?? null }
      : { name: capability.name, summary: capability.summary, hint: capability.requestHint ?? null };
  };
}

/**
 * Whether the code uses a capability the lambda cannot use as it stands: one
 * it may not have - the code does not compile - or one keeping data that is
 * off, whose calls fail.
 */
export function wanted(capability: LambdaCapability): boolean {
  return capability.uses === true && capability.state !== 'Active';
}

/** Whether a capability waits for, or could take, a word from the site operator. */
export function asks(capability: LambdaCapability): boolean {
  return capability.state === 'Requestable' || capability.state === 'Pending' || capability.state === 'Denied';
}

/**
 * Whether its owner may ask for it now: its tier lets them, or the site
 * operator declined it where the tier still lets them ask again. A tier that
 * does not offer it is not asked; only the operator moves a lambda.
 */
export function askable(capability: LambdaCapability): boolean {
  return capability.state === 'Requestable' || (capability.state === 'Denied' && capability.rule === 'Ask');
}
