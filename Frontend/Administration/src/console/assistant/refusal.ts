import { ApiError, refusedToken } from '@genhttp-lambda/kit/api';

/**
 * Whether the operator's token was not accepted, rather than the assistant
 * refusing something: the platform's own refusals say what kind they are, and
 * a conversation that is gone is no reason to lock the panel.
 */
export const turnedAway = (error: unknown) => refusedToken(error) && (error as ApiError).status !== 404 && !(error as ApiError).kind;
