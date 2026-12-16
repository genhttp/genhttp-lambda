import MarkdownIt from 'markdown-it';
import type Token from 'markdown-it/lib/token.mjs';

/**
 * What the agent answered, as markup: the markdown a model writes - links,
 * lists, emphasis, code, a table of figures - rendered with markdown-it, the
 * library the documentation of a version is rendered with (markdown.ts), set
 * up for a conversation rather than a page.
 *
 * Raw HTML is off, so nothing the model wrote is ever markup of its own. A
 * link leads only to an address on the web or to mail, in a tab of its own:
 * the page it is shown on is the workspace or the editor, whose address holds
 * the key to an app, and a relative link has nowhere to lead from there. A
 * picture is not fetched - the agent quotes what it found while researching,
 * and the owner's browser would ask a stranger's server for it - but given as
 * a link to it. A heading is a line in bold: an answer is a few paragraphs,
 * not a document with sections.
 *
 * Only an address written out is a link, never a name that merely looks like
 * one: Program.cs and README.md are files, not sites in Czechia and Moldova.
 *
 * Loaded by Reply when an answer is first shown, so the pages that show none
 * - the front page above all - do not download it.
 */

const parser = new MarkdownIt({ html: false, linkify: true, breaks: true, typographer: false });

parser.linkify.set({ fuzzyLink: false });

const leads = (href: string) => /^(https?:|mailto:)/i.test(href);

/** The link_close that ends the link opened at index; links do not nest. */
function closing(tokens: Token[], index: number): Token | undefined {
  return tokens.slice(index + 1).find((token) => token.type === 'link_close');
}

parser.renderer.rules.link_open = (tokens, index, options, _env, self) => {
  const token = tokens[index];
  const href = token.attrGet('href') ?? '';

  if (leads(href)) {
    token.attrSet('target', '_blank');
    token.attrSet('rel', 'noreferrer noopener');
  } else {
    // words, with a hint of where they were meant to lead
    token.tag = 'span';
    token.attrs = href ? [['title', href]] : null;

    const end = closing(tokens, index);

    if (end) {
      end.tag = 'span';
    }
  }

  return self.renderToken(tokens, index, options);
};

parser.renderer.rules.image = (tokens, index, options, env, self) => {
  const token = tokens[index];
  const src = token.attrGet('src') ?? '';
  const alt = self.renderInlineAsText(token.children ?? [], options, env) || src;

  if (!leads(src)) {
    return parser.utils.escapeHtml(alt);
  }

  return `<a href="${parser.utils.escapeHtml(src)}" target="_blank" rel="noreferrer noopener">${parser.utils.escapeHtml(alt)}</a>`;
};

parser.renderer.rules.heading_open = () => '<p><strong>';
parser.renderer.rules.heading_close = () => '</strong></p>\n';

/** An answer, as markup to be put into an element with the markdown and answer classes. */
export function renderAnswer(text: string): string {
  return parser
    .render(text.trim())
    // a wide table scrolls on its own rather than widening the conversation
    .replaceAll('<table>', '<div class="table-frame"><table>')
    .replaceAll('</table>', '</table></div>');
}
