/**
 * Where the assistant is asked from elsewhere in the panel: a link that opens
 * a new conversation with something to start from already in the box.
 *
 * The link names what it is about and nothing else - the number of a problem,
 * the key of a lambda - and the words are written here. What a problem or a
 * lambda says of itself was written by somebody else, and does not belong
 * into a message the operator sends in their own name. Nothing is sent by
 * following such a link, wherever it came from.
 */

export const askAboutProblem = (id: number) => `/admin/assistant?problem=${id}`;

export const askAboutLambda = (publicKey: string) => `/admin/assistant?lambda=${encodeURIComponent(publicKey)}`;

/** What the box starts with, for a link that names something it can be about. */
export function startOf(params: URLSearchParams): string | null {
  const problem = params.get('problem');

  if (problem && /^\d{1,12}$/.test(problem)) {
    return `Look into problem #${problem}: find out what causes it and fix it. If it takes a change to a lambda, leave it in a draft and tell me what you changed.`;
  }

  const lambda = params.get('lambda');

  if (lambda && /^[a-z0-9-]{1,64}$/i.test(lambda)) {
    return `About the lambda ${lambda}: `;
  }

  return null;
}

/** What an operator might want first, offered before anything was said: put into the box, to be sent or changed. */
export const STARTERS: { title: string; prompt: string }[] = [
  {
    title: 'Review open problems',
    prompt: 'Go through the open problems. For each, tell me what is wrong, what causes it and what you would do about it. Do not change anything yet.',
  },
  {
    title: 'Summarize recent usage',
    prompt: 'Summarize how this installation was used over the last seven days: traffic, the busiest lambdas, what is new, and anything unusual.',
  },
  {
    title: 'Check failing lambdas',
    prompt: 'Find the lambdas that answered with server errors recently, read their logs and code, and explain the cause of each.',
  },
  {
    title: 'See what takes up space',
    prompt: 'What takes up the most disk space? List the largest lambdas, whether they are still used, and what could be cleaned up.',
  },
  {
    title: 'Check lambdas against the guide',
    prompt: 'Check the lambdas against the section I added to the platform guide and list those that do not follow it, with what would have to change. Do not change anything yet.',
  },
];
