import assert from 'node:assert/strict';
import test from 'node:test';

import { eventsOf, type StreamedEvent } from './stream.ts';

/*
 * Reading a stream of server-sent events by hand, which the panel's assistant
 * does because its route asks for a token.
 */

/** A response that arrives in pieces of a size, cut wherever that falls. */
function arriving(text: string, size: number): ReadableStream<Uint8Array> {
  const bytes = new TextEncoder().encode(text);

  return new ReadableStream({
    start(controller) {
      for (let at = 0; at < bytes.length; at += size) {
        controller.enqueue(bytes.slice(at, at + size));
      }

      controller.close();
    },
  });
}

async function read(text: string, size = 1024): Promise<StreamedEvent[]> {
  const read: StreamedEvent[] = [];

  for await (const event of eventsOf(arriving(text, size))) {
    read.push(event);
  }

  return read;
}

test('events are whole however the response was cut, within a character even', async () => {
  const text = 'event: progress\ndata: {"reply":"Größe ✓"}\n\n: still here\n\nevent: progress\r\ndata: {"reply":"zwei"}\r\n\r\n';
  const expected = [{ event: 'progress', data: '{"reply":"Größe ✓"}' }, { event: 'progress', data: '{"reply":"zwei"}' }];

  for (const size of [1, 2, 3, 7, 1024]) {
    assert.deepEqual(await read(text, size), expected, `in pieces of ${size}`);
  }
});

test('lines of one event belong together, a name lasts for its event only, and a broken end is no event', async () => {
  assert.deepEqual(await read('event: progress\ndata: a\ndata: b\n\ndata: c\n\nevent: progress\ndata: half'), [
    { event: 'progress', data: 'a\nb' },
    { event: 'message', data: 'c' },
  ]);
});
