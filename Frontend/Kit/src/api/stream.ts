/** One event of a stream of server-sent events: its name, and what it says. */
export interface StreamedEvent {
  event: string;
  data: string;
}

/**
 * The lines of a response, as they arrive. A piece of it ends anywhere, within
 * a character even, so what is not a whole line yet waits for the rest - and
 * is no line where the stream broke off in it.
 */
async function* linesOf(body: ReadableStream<Uint8Array>): AsyncGenerator<string> {
  const reader = body.getReader();
  const decoder = new TextDecoder();

  let rest = '';

  try {
    for (;;) {
      const { value, done } = await reader.read();

      if (done) {
        return;
      }

      const lines = (rest + decoder.decode(value, { stream: true })).split('\n');
      rest = lines.pop() ?? '';

      for (const line of lines) {
        yield line.endsWith('\r') ? line.slice(0, -1) : line;
      }
    }
  } finally {
    // whoever stops listening closes the connection with it
    await reader.cancel().catch(() => undefined);
  }
}

/**
 * The events of a response, as they arrive - for a stream a browser's own
 * EventSource cannot ask for, since it sends no header.
 *
 * A comment, which is what keeps a quiet stream open, is no event; neither is
 * what the stream broke off in.
 */
export async function* eventsOf(body: ReadableStream<Uint8Array>): AsyncGenerator<StreamedEvent> {
  let event = 'message';
  let data: string[] = [];

  for await (const line of linesOf(body)) {
    if (line === '') {
      if (data.length > 0) {
        yield { event, data: data.join('\n') };
      }

      event = 'message';
      data = [];
    } else if (line.startsWith('event:')) {
      event = line.slice(6).trim();
    } else if (line.startsWith('data:')) {
      data.push(line.slice(5).replace(/^ /, ''));
    }
  }
}
