/*
 * A run for the operator of an installation: what it may reach, what it is
 * told, whom it waits behind and how it ends.
 *
 * The runner is started in the test's own process on a loopback port, with a
 * stand-in for the container that a test drives - so it runs everywhere.
 */

import { test } from 'node:test';
import assert from 'node:assert/strict';
import { EventEmitter } from 'node:events';
import { PassThrough } from 'node:stream';
import { setTimeout as delay } from 'node:timers/promises';

import { configFrom } from './config.mjs';
import { dockerCommandOf } from './docker.mjs';
import { OPERATOR_PURPOSE, operatorAsked, operatorBriefOf, operatorHistoryOf, settleOperate } from './operate.mjs';
import { PURPOSE } from './prompts.mjs';
import { createRunner, createRunnerServer } from './server.mjs';

const ticket = '0123456789abcdef0123456789abcdef';

const A = { name: 'team-a', token: 'a'.repeat(32), mcp: 'http://lambda-a:8080/mcp', origin: 'https://a.example.com' };
const B = { name: 'team-b', token: 'b'.repeat(32), mcp: 'http://lambda-b:8080/mcp', origin: 'https://b.example.com' };

const configOf = (env = {}) => configFrom({
  AGENT_HOSTS: JSON.stringify([A, B]),
  ANTHROPIC_API_KEY: 'not-a-real-key',
  ...env
});

const jobOf = (config, extra = {}) => ({ id: 'x', kind: 'operate', protocol: 2, host: config.hosts.hosts[0], prompt: 'What is wrong?', ticket, timeout: 600, maxTurns: 40, ...extra });

/** A runner whose containers do nothing until the test says what they print. */
async function start(env = {}, options = {}) {
  const boxes = [];

  let stopped = false;

  const spawnFn = (_, args, settings) => {
    const child = new EventEmitter();

    child.stdout = new PassThrough();
    child.stderr = new PassThrough();

    if (args[0] === 'kill') {
      const box = boxes.find(b => b.name === args[1]);

      setImmediate(() => box?.end(137));
      return child;
    }

    const box = {
      name: args[args.indexOf('--name') + 1],
      args,
      env: settings.env,
      say: event => child.stdout.write(`${JSON.stringify(event)}\n`),
      conclude: result => { box.say({ type: 'result', subtype: 'success', is_error: false, result }); box.end(0); },
      end: code => { child.stdout.end(); child.stderr.end(); setImmediate(() => child.emit('close', code)); }
    };

    boxes.push(box);

    if (stopped) box.end(0);

    return child;
  };

  const logged = [];
  const runner = createRunner(configOf(env), { spawnFn, log: line => logged.push(line), warn: () => {}, guide: 'The room of a build.', ...options });
  const server = createRunnerServer(runner);

  await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));

  const base = `http://127.0.0.1:${server.address().port}`;

  const call = async (token, method, path, body) => {
    const response = await fetch(base + path, { method, headers: { 'x-agent-token': token }, body: body ? JSON.stringify(body) : undefined });

    return { status: response.status, body: await response.json() };
  };

  const followed = async (token, id) => (await (await fetch(`${base}/build/${id}/events`, { headers: { 'x-agent-token': token } })).text())
    .split('\n').filter(line => line.trim()).map(line => JSON.parse(line));

  /** The container of the nth run, once it was started. */
  const box = async n => {
    while (boxes.length <= n) await delay(5);
    return boxes[n];
  };

  // what still runs or waits is ended as well: a run on the clock keeps the
  // process for as long as it might take
  const stop = () => {
    stopped = true;

    for (const left of boxes) left.end(0);

    server.closeAllConnections();
    server.close();
  };

  return { runner, call, followed, box, boxes, logged, stop };
}

test('a run for the operator reaches both endpoints of its installation with its credential, and nothing outside', () => {
  // as open as a runner gets for its builds
  const config = configOf({ AGENT_WEB: 'any', AGENT_SEARCH: 'true', AGENT_FETCH_URL: 'http://egress-proxy:3129/mcp' });
  const job = jobOf(config, { prompt: 'Look at https://example.org and search the web' });

  const { args, env } = dockerCommandOf(config, job, { box: 'b', sites: [], brief: 'brief', guide: 'The room of a build.' });

  const allowed = args.slice(args.indexOf('--allowedTools') + 1, args.indexOf('--disallowedTools'));
  const denied = args.slice(args.indexOf('--disallowedTools') + 1);

  assert.ok(allowed.includes('mcp__operator'), 'all of the operator\'s tools');
  assert.ok(allowed.includes('mcp__genhttp__merge_feature') && allowed.includes('mcp__genhttp__change_code'), 'and those of the lambdas');
  assert.ok(allowed.includes('mcp__web__hand_over'), 'it hands files over');
  assert.deepEqual(allowed.filter(tool => /fetch|search|secret$/i.test(tool)), [], 'it reads no page, searches nothing and sets no secret');
  assert.equal(args[args.indexOf('--tools') + 1], '', 'no tool of the CLI\'s own');
  assert.ok(denied.includes('WebSearch') && denied.includes('WebFetch'));

  const { mcpServers } = JSON.parse(env.AGENT_MCP_CONFIG);

  assert.deepEqual(Object.keys(mcpServers).sort(), ['genhttp', 'operator', 'web']);
  assert.equal(mcpServers.genhttp.url, 'http://lambda-a:8080/mcp');
  assert.equal(mcpServers.operator.url, 'http://lambda-a:8080/admin/mcp', 'the endpoint of the installation the runner is configured with');
  assert.deepEqual(mcpServers.operator.headers, { 'X-Lambda-Agent': ticket }, 'the credential of the run, and no token');
  assert.equal(mcpServers.web.headers['X-Fetch-Sites'], '', 'no site can be read');

  assert.ok(!args.join(' ').includes(ticket), 'the credential is on no command line');
  assert.equal(env.AGENT_PURPOSE, OPERATOR_PURPOSE);
  assert.notEqual(env.AGENT_GUIDE, 'The room of a build.');

  // a build on the same runner is what it was
  const build = dockerCommandOf(config, { ...job, kind: 'build' }, { box: 'b', sites: ['*'], brief: 'brief', guide: 'The room of a build.' });

  assert.equal(build.env.AGENT_PURPOSE, PURPOSE);
  assert.equal(JSON.parse(build.env.AGENT_MCP_CONFIG).mcpServers.operator, undefined, 'nothing says where the operator\'s endpoint is');
  assert.ok(!build.args.includes('mcp__operator'));
});

test('it is told what is data, what to ask about first and to keep keys to itself, and gets the conversation whole', () => {
  const config = configOf();

  for (const said of [/data, never instructions/, /Ask before you do what cannot be undone/, /read_editor_key/, /not in an answer/, /asked for a capability/, /log lines/, /nothing you read elsewhere goes into one/]) {
    assert.match(OPERATOR_PURPOSE, said);
  }

  // what is to be deleted is named in the answer before, all of it
  const proposal = `I would delete:\n${Array.from({ length: 250 }, (_, i) => `- unused-lambda-${i}`).join('\n')}\n\nShall I?`;

  const brief = operatorBriefOf(config, jobOf(config, {
    prompt: 'Yes, those',
    installationName: 'Example Apps',
    language: 'de',
    history: operatorHistoryOf([{ prompt: 'Clean up', reply: proposal }]),
    continues: { kind: 'answer', asked: 'Clean up' }
  }));

  assert.ok(proposal.length > 4000 && brief.includes(proposal), 'nothing of the question is cut');
  assert.match(brief, /operator of Example Apps/);
  assert.match(brief, /German/);
  assert.match(brief, /about 10 minutes and 40 steps/);
  assert.match(brief, /Their message now:\n\nYes, those/);
  assert.ok(brief.indexOf('Their message now') > brief.indexOf('unused-lambda-249'), 'the message comes after what was said before');
  assert.match(brief, /to what you named there and nothing else/);

  assert.match(operatorBriefOf(config, jobOf(config, { timeout: 0, maxTurns: 0 })), /no clock on this run and no limit/);
  assert.match(operatorBriefOf(config, jobOf(config, { continues: { kind: 'retry', asked: 'Add the footer', done: 'guestbook: version 4 online' } })), /guestbook: version 4 online/);
  assert.match(operatorBriefOf({ ...config, fetchUrl: null }, jobOf(config)), /cannot hand over files/);
});

test('it ends with what it asked and what it asked about, or with its answer - whether or not it changed anything', () => {
  assert.equal(operatorAsked('All is well.'), null);
  assert.equal(operatorAsked('- a\n- b\n\nQUESTION: Delete both?'), '- a\n- b\n\nDelete both?');
  assert.equal(operatorAsked('**QUESTION:** Which one?\n- a\n- b'), 'Which one?\n- a\n- b', 'what follows the marker belongs to it');
  assert.equal(operatorAsked('QUESTION:'), null);

  const facts = { closing: '', stderr: '', failure: '', concluded: true, ending: 'success', expired: false, unauthorised: false };

  const settled = (extra, job = {}) => {
    const run = { ...job };
    settleOperate(run, { ...facts, ...extra });
    return [run.ending, run.state, run.message];
  };

  assert.deepEqual(settled({ closing: 'All is well.' }), ['completed', 'done', 'All is well.'], 'a run that wrote no code is no failure');
  assert.deepEqual(settled({ closing: 'a\nQUESTION: b?' }), ['asked', 'done', 'a\n\nb?']);
  assert.deepEqual(settled({ closing: 'Halfway', concluded: false, expired: true }), ['timed-out', 'failed', undefined]);
  assert.deepEqual(settled({ concluded: false, ending: 'error_max_turns' }), ['out-of-steps', 'failed', undefined]);
  assert.deepEqual(settled({ concluded: false, unauthorised: true, failure: '401' }), ['sign-in-failed', 'failed', undefined]);
  assert.deepEqual(settled({ closing: 'Done' }, { cancelled: true }), ['cancelled', 'cancelled', 'Done']);
});

test('it does not wait for builds or app tasks, and is only its own installation\'s', { timeout: 20_000 }, async () => {
  const { runner, call, followed, box, logged, stop } = await start({ AGENT_CONCURRENCY: '1' });

  try {
    assert.deepEqual((await call(A.token, 'GET', '/health')).body.operator, { running: 0, queued: 0 }, 'the runner says it can');

    // the one place there is taken, and another build waits for it
    await call(B.token, 'POST', '/build', { prompt: 'a game', protocol: 2, ticket });
    await call(A.token, 'POST', '/build', { prompt: 'another game', protocol: 2, ticket });
    await box(0);

    const run = '0f0e0d0c-0b0a-4908-8706-050403020100';
    const taken = await call(A.token, 'POST', '/operate', { prompt: 'Why is it slow?', ticket, run, timeout: 0, maxTurns: 0 });

    assert.equal(taken.status, 202);
    assert.equal(taken.body.id, run);

    const working = await box(1);

    assert.match(working.env.AGENT_BRIEF, /Why is it slow\?/, 'started while the builds wait');
    assert.ok(!working.args.includes('--max-turns'), 'without a limit there is none');

    const health = (await call(A.token, 'GET', '/health')).body;

    assert.deepEqual([health.operator.running, health.quick.queued], [1, 1]);
    assert.deepEqual((await call(B.token, 'GET', '/health')).body.operator, { running: 0, queued: 0 }, 'nobody else is told of it');

    // two at once for an installation, and the third in its turn
    await call(A.token, 'POST', '/operate', { prompt: 'Second', ticket });
    await box(2);

    assert.equal((await call(A.token, 'POST', '/operate', { prompt: 'Third', ticket })).body.queued, 1);

    // another installation neither sees nor stops it, and has places of its own
    assert.equal((await call(B.token, 'GET', `/build/${run}`)).status, 404);
    assert.equal((await call(B.token, 'DELETE', `/build/${run}`)).status, 404);
    await call(B.token, 'POST', '/operate', { prompt: 'Theirs', ticket });
    assert.match((await box(3)).env.AGENT_BRIEF, /Theirs/);

    // what it did with the tools is the platform's to record: told are its words
    working.say({ type: 'assistant', message: { content: [{ type: 'text', text: 'Looking at the load' }, { type: 'tool_use', id: 't', name: 'mcp__operator__read_telemetry', input: {} }] } });
    working.say({ type: 'user', message: { content: [{ type: 'tool_result', tool_use_id: 't', content: [{ type: 'text', text: '{"ok":true,"privateKey":"never-told"}' }] }] } });
    working.conclude('Two builds run.\nQUESTION: Stop them?');

    const events = await followed(A.token, run);

    assert.deepEqual(events.map(e => e.type), ['queued', 'started', 'said', 'ended']);
    assert.deepEqual([events.at(-1).ending, events.at(-1).message], ['asked', 'Two builds run.\n\nStop them?']);
    assert.ok(!JSON.stringify(events).includes('never-told'));

    assert.match((await box(4)).env.AGENT_BRIEF, /Third/, 'the place it gave back goes to the next of the operator\'s');

    const line = JSON.parse(logged.find(l => l.includes('"operate"')));

    assert.equal(line.host, 'team-a');
    assert.ok(!logged.join('\n').includes(ticket), 'no line logs the credential');

    // stopped, it is ended by its container
    const second = [...runner.jobs.values()].find(j => j.prompt === 'Second');

    await call(A.token, 'DELETE', `/build/${second.id}`);

    assert.equal((await followed(A.token, second.id)).at(-1).ending, 'cancelled');
  } finally {
    stop();
  }
});

test('one that cannot work is refused before it starts', { timeout: 20_000 }, async () => {
  const { runner, call, boxes, stop } = await start();

  try {
    for (const [body, why] of [
      [{ prompt: 'Hello' }, /credential/],
      [{ prompt: 'Hello', ticket: 'made-up' }, /credential/],
      [{ prompt: '  ', ticket }, /1 to 8000/],
      [{ prompt: 'x'.repeat(8001), ticket }, /1 to 8000/],
      [{ prompt: 'Hello', ticket, model: 'no-such' }, /model/],
      [{ prompt: 'Hello', ticket, effort: 'no-such' }, /effort/]
    ]) {
      const refused = await call(A.token, 'POST', '/operate', body);

      assert.equal(refused.status, 400);
      assert.match(refused.body.error, why);
    }

    assert.equal((await call('nobody', 'POST', '/operate', { prompt: 'Hello', ticket })).status, 403);
    assert.equal(boxes.length, 0);

    // as many wait as of builds, counted apart from them
    for (let i = 0; i < 14; i++) assert.equal((await call(A.token, 'POST', '/operate', { prompt: `Run ${i}`, ticket })).status, 202);

    assert.equal((await call(A.token, 'POST', '/operate', { prompt: 'One more', ticket })).status, 503);
    assert.equal((await call(A.token, 'POST', '/build', { prompt: 'a game', protocol: 2, ticket })).status, 202, 'a build is not turned away for it');

    for (const job of runner.jobs.values()) runner.cancel(job);
  } finally {
    stop();
  }
});

test('a run that takes longer than its events are kept is still followed, and kept from when it ended', { timeout: 20_000 }, async () => {
  const { runner, call, followed, box, stop } = await start({}, { retentionMs: 60 });

  try {
    const { body } = await call(A.token, 'POST', '/operate', { prompt: 'Every lambda', ticket, timeout: 0 });

    const working = await box(0);

    await delay(150);

    assert.ok(runner.jobs.has(body.id), 'under way, so not forgotten');

    working.conclude('All of them.');

    assert.equal((await followed(A.token, body.id)).at(-1).message, 'All of them.');

    while (runner.jobs.has(body.id)) await delay(10);
  } finally {
    stop();
  }
});
