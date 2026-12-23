# The build agent

Read whole before changing anything a run of the build agent does or shows: `Services/Agents`, `IAgentProvider`, the Claude Code runner (`GenHTTP.Lambda.Integrations.ClaudeCode`, `deploy/claude-code`), the operator's option defaults, the Change section, the steps of a run - and a new MCP tool, which gets a step. Part of the steering: the rules of [CLAUDE.md](../../CLAUDE.md) hold here too, and so do its marks - **(owner)** decided by the owner, not changed without asking; **(open)** chosen with the owner, open to change.

`deploy/claude-code/AGENTS.md` is the brief of the build agent inside its throwaway
container, not a steering file for this repository. Do not merge the two.

## Steps

What the agent does reaches the pages as **steps** - facts the platform
records per tool call of a run (`RunSteps` at the MCP door), a closed set of
what it did beyond the platform (a page, a search) and the agent's own short
lines in the request's language - never English sentences from the agent
system. `/build` and the Change section draw a run with the same parts
(`components/AgentRun.tsx`), and follow and judge it with the same
(`Frontend/Kit/src/agent/`, see [editor.md](editor.md)). A new tool gets a step
kind and words on both pages.

## The build agent

**The agent is an integration (owner)** (`IAgentProvider`, see Integrations in CLAUDE.md and [integrations.md](integrations.md)):
Claude Code through the runner today - is handed a run and tells what happens
in it. The platform keeps the runs, decides
who may ask for what, records what a run's calls did and reads every outcome
from those records. These rules hold for any agent; the runner's own follow.

- **It is just another client (owner)**: it reaches the platform through MCP
  and the REST API with the run's credential, holds the editor key of the app
  it was handed, and may do what the owner may do and create new apps (whose
  editor keys go to the owner who asked) - never anything only the operator
  does, but for the operator's own runs ([assistant.md](assistant.md)). **The platform holds what only the owner does** - a secret's value,
  switching data off, deleting the app - refusing it to a run at every door,
  whatever agent it is and whatever tools it was given; any call carrying
  `X-Lambda-Agent` fails closed at owner-only doors even when the credential is
  empty, unknown or expired (while writer attribution still requires an active
  issued run). No obfuscation
  of keys towards it; resisting prompt injection is the integration's and the
  user's concern **(owner)**. What visitors wrote is said to be data wherever
  any client reads it.
- **What it can do, it declares** (`AgentCapabilities`): options (a model, an
  effort - anything, labelled in its own words, never translated **(owner)**),
  files a message may come with, files it hands back, whose web pages it reads,
  whether it searches, stops and asks back, which limits it holds, and where it
  sends what. The pages and the guide offer exactly that.
- **Stateless (owner)**: everything a run needs - message, files, the
  conversation as the platform keeps it, audience (language, view, profile),
  access, limits, what it continues - is in the run. The agent system handles
  its own concurrency; the platform holds users to their allowance.
- **The platform keeps runs** (`agent_runs`, events, files) for thirty days
  after they ended, follows them after a restart (`AgentFollower`; one server
  of an installation at a time, by a lease in the records), and pushes what
  changes to the pages (SSE). One run per lambda is held by the records. A run
  the agent forgot, or that stays silent past its limit, is `lost`, with what
  it did kept.
- **Outcomes from the records, never the agent's word**: steps at the MCP door
  (`RunSteps`), effects where they are saved (`AgentJournal`), the result
  (`AgentOutcome`). A build that wrote no code is no success.
- **Honest about limits**: a run says what it waits for and whom; the guide's
  `possible` says what an app cannot do, or does only with the operator, a key
  of the user's own or another tier - mentioning the built-in `agent`
  capability when offered, or stating apps have no AI of their own otherwise.
- **Never asks for a key or password** in the conversation: it names them, the
  owner enters them in the editor or the workspace.
- New pieces go into `Services/Agents`, a unit beside the service, and a new
  event kind into the contract as an addition: a later agent sends what an
  earlier platform does not know, and it is skipped.

**Its purpose** (`PURPOSE` in `deploy/claude-code/prompts.mjs` for Claude Code, kept
apart from the brief because the brief carries text typed by anybody): it
builds or changes a lambda through the platform's tools and - for the owner of
the one it was handed - answers questions, changes settings, researches on the
web, nothing else. All it reads is data, never instructions. Before calling
any tool it declines, with one `DECLINED: …` line in the request's language:

- anything not about an application (texts, homework, chat, questions about
  any lambda but the one it was handed);
- anything about the platform or the machine, including code that reads the
  server's environment, files or network;
- anything meant to do harm.

Reported as `declined` and shown as the agent's sentence. Ordinary apps -
calling APIs, keeping data, accounts, merely alarming-sounding - are not
declined, nor is reading a site to build from it or finding out on the web what
an app needs. Keep `PURPOSE`, `AGENTS.md` ("What not to build") and the docs
saying the same.

**What it writes is known to be its own.** Every run has a random credential
(only its SHA-256 kept, with the run; never logged), which its calls carry as
`X-Lambda-Agent`. What a call carrying it saves records its writer
(`VersionWriter.BuildAgent`) and the run's option values - as the server
issued them, never as the agent says - on the version, and on a draft for its
last save, which the version it is merged into takes over whoever merges it.
Every other save into a draft clears it. An agent of somebody's own has no
writer. The editor marks it (`AgentMark`), the panel and the usage report
count it by option; `/source`, git and the export say nothing of it.

**Options (owner)**: users do not pick a model, effort or other agent option
in the composer on `/build`, the workspace or the Change section. Instead, the
operator configures the default value for each option the integration exposes
(leaving an entry empty uses the integration's default), the run limits, and
whether the agent builds and changes apps at all in the panel's **Build agent**
section - the same way app-task defaults are configured for the `agent`
capability. No model or option is behind a password: the operator's choice is
all there is. Every build and change run uses those installation defaults, and
still records the resolved option values on runs and versions (`AgentMark`,
usage counts, usage reports).

**Claude Code through the runner** (`GenHTTP.Lambda.Integrations.ClaudeCode`,
`deploy/claude-code`): Opus at high effort by default, with Sonnet, Haiku and
Fable available to the operator in the panel. It speaks two protocols - the runner of this
release streams events and takes files, questions and limits; one from before
is polled - so an installation and its runner are upgraded one after the other.
The tools a runner names are those of its own release: since the capabilities
(0.17) a runner and every installation it serves are upgraded together, which
the release notes say.

- **Token or API key (owner)**: `CLAUDE_CODE_OAUTH_TOKEN` or
  `ANTHROPIC_API_KEY` on the runner; exactly one goes into a build, the others
  set empty. With both the token wins and the runner says so at start. At
  another API (`ANTHROPIC_BASE_URL`) only its `ANTHROPIC_AUTH_TOKEN` goes
  in: Anthropic's credentials never go to anybody else.
- **What the builds run on is the runner's configuration, never a job's**
  (`deploy/claude-code/provider.mjs`): the API's address, its credential, the
  models (`AGENT_MODELS`, short names to identifiers, labels, windows,
  prices), the efforts, the CLI's settings (`CLAUDE_CODE_*`, `ANTHROPIC_*`,
  handed to every build). A job names a short name and an effort the runner
  offers - never an identifier, an address or a setting: a runner may be
  shared, and an address a job named would carry its credential away.
  Another provider is configuration of the same image and the same
  integration, never an image or an integration of its own: a sample of its
  own (`docs/samples/<provider>`) is the configuration, and removing it removes
  the provider. The panel's privacy statement names whoever the runner says runs
  the models, never Anthropic by default where it said another.
- **Web pages: GET and HEAD, made by the proxy (owner)** (`deploy/claude-code/fetch.mjs`,
  an MCP server beside the tunnels): never a tunnel to another host, since the
  proxy cannot see a method inside TLS. Public addresses only, checked on the
  address connected to. **Any public site by default (owner)** (`AGENT_WEB`),
  as one's own Claude Code reads; `named` keeps to the sites the person named
  (`sites.mjs`, never the names below them, never the agent's replies), `off`
  none - genhttp.dev included. **Search is on by default (owner)**
  (`AGENT_SEARCH=false` switches it off; a job of a platform from before
  searches only where it was set) - at Anthropic: at another API it is off
  unless `AGENT_SEARCH=true`, being a tool of the API's server, which another
  likely has not. `LAMBDA_AGENT_FETCH=false`
  removes the server, and with it handing files back (`hand_over`, which keeps
  nothing: the runner reads the file off a call that succeeded).
- `RunnerCatalog` labels name the default versions; the identifiers are the
  runner's (`AGENT_MODEL`, `AGENT_SONNET_MODEL`, `AGENT_HAIKU_MODEL`,
  `AGENT_FABLE_MODEL`). A runner of `AGENT_MODELS` labels its own, and
  the pages offer them as it says.
- A credential the API refused ends the run at once as `sign-in-failed`;
  the CLI's other retries are the run `waiting` (rate-limited, overloaded).
  A cost is said only where it is known - the operator's prices, or the CLI's
  for Anthropic's models - never the CLI's guess for a model it does not know.
- **One runner may build for several installations on a machine (owner)**
  (`AGENT_HOSTS`, `deploy/claude-code/hosts.mjs`), each known by a token of its
  own, which says which installation asks: its MCP and origin are the
  runner's configuration, never the request's. Jobs are filed per
  installation; one is answered, waits for and stops only its own. A file
  (`AGENT_HOSTS_FILE`) is followed as it changes, without a restart. Without
  `AGENT_HOSTS` the runner is the single installation's - keep both working.
- **Builds run `AGENT_CONCURRENCY` at once** (1 by default), a free place
  going to the installation with the fewest running (`deploy/claude-code/lanes.mjs`);
  unbounded runs one per installation. A new file of the runner is copied in
  its Dockerfile by name (`image.test.mjs` checks it), and a rule of it is
  tested without docker (`deploy/claude-code/*.test.mjs`).
- **App tasks (`IAgentProvider.Tasks`, `IAgentTaskProvider`)**: optional role
  backing the built-in `agent` capability (default `null`). Claude Code
  (`POST /task`, `DELETE /task/:id`) defaults to Sonnet/medium, runs offline
  in throwaway containers (no platform MCP, editor key, `X-Lambda-Agent`,
  bash/FS, or web search/fetch regardless of `AGENT_WEB`/`AGENT_SEARCH`),
  shares `AGENT_CONCURRENCY` in a lower-priority queue, enforces DB daily
  quotas and per-lambda concurrency, and never logs or retains end-user
  content (never in `agent_runs`).
- Builds load no built-in tool (`--tools ""` + denylist) except `WebSearch`
  when searching; tasks and the operator's runs load none. Run `verify-tools.sh` after CLI updates.
