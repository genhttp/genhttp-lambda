import type { AgentOffer, OfferedOption } from '../api';

/**
 * The options of the installation's agent as the offer describes them,
 * used for display ordering and human-readable value labels.
 */
export function optionsOf(offer: AgentOffer | null | undefined): OfferedOption[] {
  return offer?.options ?? [];
}

/**
 * Formats the option values a run executed on using the integration's display
 * labels (falling back to raw value names) in the integration's option order.
 * The labels are the integration's own, the same in every language.
 */
export function formatOptionLabels(
  offer: AgentOffer | null | undefined,
  values: Record<string, string> | null | undefined,
): string {
  if (!values) {
    return '';
  }

  const options = optionsOf(offer);
  const order = [...options.map((o) => o.name), ...Object.keys(values).filter((name) => !options.some((o) => o.name === name))];

  return order
    .filter((name) => values[name])
    .map((name) => options.find((o) => o.name === name)?.values.find((v) => v.name === values[name])?.label ?? values[name])
    .join(' · ');
}
