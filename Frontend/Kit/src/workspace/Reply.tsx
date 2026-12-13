import { useEffect, useState } from 'react';

type Render = (text: string) => string;

let loaded: Render | null = null;
let loading: Promise<Render> | null = null;

/** The renderer of answers, downloaded once, by the first answer shown. */
function load(): Promise<Render> {
  loading ??= import('./answer').then((module) => (loaded = module.renderAnswer));

  return loading;
}

/**
 * What the agent answered, in the markdown a model writes (see answer.ts for
 * how it is rendered, and what is not). Plain text until the renderer has
 * arrived - and for good, should it never: a page open across a release asks
 * for a part that is gone, and the answer is still there to read.
 */
export function Reply({ text }: { text: string }) {
  const [render, setRender] = useState<Render | null>(() => loaded);

  useEffect(() => {
    let alive = true;

    if (!render) {
      load()
        .then((found) => alive && setRender(() => found))
        .catch(() => undefined);
    }

    return () => {
      alive = false;
    };
  }, [render]);

  if (!render) {
    return <div className="whitespace-pre-line">{text.trim()}</div>;
  }

  return <div className="markdown answer whitespace-normal" dangerouslySetInnerHTML={{ __html: render(text) }} />;
}
