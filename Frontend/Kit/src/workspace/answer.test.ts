import assert from 'node:assert/strict';
import test from 'node:test';

import { renderAnswer } from './answer.ts';

/*
 * How an answer of the agent is rendered: what a model writes becomes
 * markup, and nothing it writes leads anywhere but to the web or to mail, or
 * fetches anything from the owner's browser. Node runs it as it is, without
 * a build (CI's "Test the kit").
 */

test('a link to the web opens in a tab of its own', () => {
  const html = renderAnswer('See [the docs](https://example.com/docs) for more.');

  assert.match(html, /<a href="https:\/\/example\.com\/docs" target="_blank" rel="noreferrer noopener">the docs<\/a>/, 'a markdown link is a link');
});

test('an address written out is a link, a file name is not', () => {
  const html = renderAnswer('It is online at https://scores.example.com. I changed Program.cs and README.md.');

  assert.match(html, /<a href="https:\/\/scores\.example\.com"[^>]*>https:\/\/scores\.example\.com<\/a>\./, 'the address is linked, without the full stop');
  assert.doesNotMatch(html, /href="http:\/\/Program\.cs"|href="http:\/\/README\.md"/, 'file names are no addresses');
});

test('a link with nowhere to lead stays words', () => {
  const html = renderAnswer('Open [the scores](api/scores), not [this](javascript:alert(1)).');

  assert.doesNotMatch(html, /<a /, 'neither a relative nor a script link is a link');
  assert.match(html, /<span title="api\/scores">the scores<\/span>/, 'the words remain, with where they meant to lead');
  assert.doesNotMatch(html, /(href|title)="javascript:/i, 'the script is no attribute, only words as they were written');
});

test('a picture is a link to it, never fetched', () => {
  const html = renderAnswer('![The logo](https://example.com/logo.png) and ![a sketch](sketch.png)');

  assert.doesNotMatch(html, /<img/, 'no picture is loaded');
  assert.match(html, /<a href="https:\/\/example\.com\/logo\.png"[^>]*>The logo<\/a>/, 'a picture on the web is a link');
  assert.match(html, /a sketch/, 'a picture with nowhere to be found is its words');
});

test('what a model writes is markup, and nothing it writes is HTML', () => {
  const html = renderAnswer([
    '## What changed',
    'The **scores** are now *sorted*,\nnewest first.',
    '',
    'What you can try:',
    '- add a score',
    '  - with a name',
    '- reload the page',
    '',
    '| Day | Visits |',
    '|-----|-------:|',
    '| Mon | 12 |',
    '',
    '```js',
    'const a = 1 < 2;',
    '```',
    '',
    '<script>alert(1)</script>',
  ].join('\n'));

  assert.match(html, /<p><strong>What changed<\/strong><\/p>/, 'a heading is a line in bold');
  assert.match(html, /<strong>scores<\/strong>.*<em>sorted<\/em>,<br>/s, 'emphasis, and a line break kept');
  assert.match(html, /<p>What you can try:<\/p>\s*<ul>/, 'a list right after a line is a list');
  assert.match(html, /<li>add a score\s*<ul>\s*<li>with a name<\/li>/, 'a list within a list');
  assert.match(html, /<div class="table-frame"><table>.*<td style="text-align:right">12<\/td>.*<\/table><\/div>/s, 'a table, in a frame that scrolls');
  assert.match(html, /<pre><code class="language-js">const a = 1 &lt; 2;/, 'code, escaped');
  assert.doesNotMatch(html, /<script>/, 'raw HTML is shown as text');
});
