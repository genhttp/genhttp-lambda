/*
 * The order jobs run in: how many at once, and whose next.
 * CI runs it with node --test 'deploy/claude-code/*.test.mjs'.
 */

import { test } from 'node:test';
import assert from 'node:assert/strict';

import { Lane } from './lanes.mjs';

const A = { name: 'a' };
const B = { name: 'b' };

const job = (host, id) => ({ host, id });

/** Takes until the lane gives nothing more, by id. */
function drain(lane) {
  const taken = [];
  let next;

  while ((next = lane.take()) !== null) taken.push(next.id);

  return taken;
}

test('one at a time by default, first come first served', () => {
  const lane = new Lane(1);

  lane.add(job(A, 1));
  lane.add(job(A, 2));

  const first = lane.take();

  assert.equal(first.id, 1);
  assert.equal(lane.take(), null);
  assert.equal(lane.placeOf(lane.queue[0]), 1);

  lane.done(first);

  assert.equal(lane.take().id, 2);
});

test('as many run at once as the lane allows', () => {
  const lane = new Lane(3);

  for (let id = 1; id <= 5; id++) lane.add(job(A, id));

  assert.deepEqual(drain(lane), [1, 2, 3]);
  assert.equal(lane.busy, 3);
  assert.equal(lane.runningOf(A), 3);
  assert.equal(lane.waitingOf(A), 2);
});

test('a free place goes to the installation with the fewest jobs running', () => {
  const lane = new Lane(2);

  lane.add(job(A, 'a1'));
  lane.add(job(A, 'a2'));
  lane.add(job(A, 'a3'));
  lane.add(job(B, 'b1'));

  // b1 is newer than a2, but A has a job running and B none
  assert.deepEqual(drain(lane), ['a1', 'b1']);

  lane.done({ host: A });

  // both have one running now: the oldest of the two goes first
  assert.deepEqual(drain(lane), ['a2']);
});

test('the unbounded lane runs one job per installation, and every installation one', () => {
  const lane = new Lane(Infinity, 1);

  lane.add(job(A, 'a1'));
  lane.add(job(A, 'a2'));
  lane.add(job(B, 'b1'));

  assert.deepEqual(drain(lane), ['a1', 'b1']);
  assert.equal(lane.waitingOf(A), 1);

  lane.done({ host: A });

  assert.deepEqual(drain(lane), ['a2']);
});

test('a job taken off the queue before it starts is gone from it', () => {
  const lane = new Lane(1);
  const waiting = job(A, 2);

  lane.add(job(A, 1));
  lane.add(waiting);

  lane.take();

  assert.equal(lane.remove(waiting), true);
  assert.equal(lane.remove(waiting), false);
  assert.equal(lane.placeOf(waiting), 0);
  assert.equal(lane.waitingOf(A), 0);
});

const task = (host, id) => ({ host, id, kind: 'task' });

test('app tasks share concurrency with builds and stay in their own lower-priority queue', () => {
  const lane = new Lane(2);

  // Two app tasks fill the shared concurrency budget
  lane.addTask(task(A, 't1'));
  lane.addTask(task(A, 't2'));
  lane.addTask(task(A, 't3'));

  assert.deepEqual(drain(lane), ['t1', 't2']);
  assert.equal(lane.busy, 2);
  assert.equal(lane.runningTasksOf(A), 2);
  assert.equal(lane.waitingTasksOf(A), 1);
  assert.equal(lane.taskPlaceOf(lane.taskQueue[0]), 1);

  // An interactive build arrives while app tasks are queued
  lane.add(job(A, 'b1'));
  assert.equal(lane.placeOf(lane.queue[0]), 1);
  assert.equal(lane.take(), null, 'shared concurrency limit is respected');

  // When a running task finishes, the interactive build runs before queued app tasks
  lane.done(task(A, 't1'));
  assert.deepEqual(drain(lane), ['b1']);
  assert.equal(lane.runningOf(A), 1);
  assert.equal(lane.runningTasksOf(A), 1);
  assert.equal(lane.waitingTasksOf(A), 1);

  // Once a slot opens and no builds wait, the queued app task proceeds
  lane.done(job(A, 'b1'));
  assert.deepEqual(drain(lane), ['t3']);

  // Removing a queued task cleanly removes it from taskQueue
  const queued = task(A, 't4');
  lane.addTask(queued);
  assert.equal(lane.removeTask(queued), true);
  assert.equal(lane.removeTask(queued), false);
  assert.equal(lane.taskPlaceOf(queued), 0);
});

test('app tasks distribute fairly across installations', () => {
  const lane = new Lane(2);

  lane.addTask(task(A, 'a1'));
  lane.addTask(task(A, 'a2'));
  lane.addTask(task(B, 'b1'));

  assert.deepEqual(drain(lane), ['a1', 'b1']);

  lane.done(task(A, 'a1'));
  assert.deepEqual(drain(lane), ['a2']);
});
