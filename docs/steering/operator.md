# Blocking, problems and the operator's doors

Read whole before changing blocking (`LambdaGuard.EnsureUnblocked`, address blocks), problems (`Services/Problems`, `IProblemReporter`), the operator's panel (`Platform/Administration`, `Frontend/Administration`) or the operator's MCP endpoint (`/admin/mcp`) - and before adding a door, an operator route or a section to the editor. The panel's Assistant and its access to the endpoint: [assistant.md](assistant.md). Part of the steering: the rules of [CLAUDE.md](../../CLAUDE.md) hold here too, and so do its marks - **(owner)** decided by the owner, not changed without asking; **(open)** chosen with the owner, open to change.

## Blocking

What the operator does about abuse (phishing, malware, attacks), in the panel
only.

- **A blocked lambda is offline and frozen**: with its previews, and every
  change refused through every door in `LambdaGuard.EnsureUnblocked` (a new
  door calls it too; `LambdaError.Blocked`, 403). The operator may only lift
  the block or delete it.
- **Reading and the export stay.** The owner sees a banner **with the
  operator's reason (owner)** (`blockReason`); refusals leave the reason out,
  since build logs may be read by others.
- Offline, out of the showcase, source not found - all back once lifted.
- **Kept until the operator decides**, never removed for going unused (its key
  would be free for whoever it was blocked for). Demos and **system lambdas
  (owner)** cannot be blocked (`TierPolicy.Blockable`).
- **The addresses a lambda was changed from are recorded**
  (`EditorAddresses`), at most hourly, for 30 days, only where the server
  keeps addresses (`LAMBDA_LOG_CLIENT_ADDRESS`), never the operator's own. The
  privacy page says so.
- **Address blocks**: never the installation's own networks
  (`LAMBDA_UNBLOCKABLE_NETWORKS` - the build agent's container gets a fresh
  address each build); the connection's address, never a forwarded one; IPv6
  by its /64. Refused first of all (`AddressBlockConcern`, outermost) with a
  plain 403 counted in memory, on every host. **The panel stays reachable
  from a blocked address (owner)**, so an operator can unblock themselves.
  **Blocks lapse after two weeks (owner)** (`AddressBlockJob`): addresses
  change hands.

## Problems

What keeps going wrong across the servers of an installation, so that the
operator works towards an empty inbox (`Services/Problems`).

- **A problem is a kind and a subject (owner)** (`ProblemKind`,
  `ProblemSubjects`): every server that sees the same thing updates one
  record - first and last seen, how often, which servers (`LambdaOptions.Node`)
  and releases (`LambdaOptions.Release`) saw it, and what was said last (every
  diagnostic of a build, capped). The kinds: the version a lambda has online,
  unblocked, does not build or start (`lambda-build`; its subject is the lambda
  and the version, so another version failing is another problem); a demo not
  prepared; a job failing three times in a row (`JobStreak`) **(open)**; the
  usage report not arriving; a secret that does not open; data of a deleted
  lambda or draft left behind. A draft failing is the owner's, not a problem.
- **Never code, secret values, file contents or editor keys (owner)** in a
  problem; a lambda is its id and its public key, kept as a label once it is
  deleted. Servers, releases and notes are the operator's: on the panel, the
  operator's API and MCP, never a door an owner uses.
- **Seen while serving, written by a job (owner)**: a source tells
  `IProblemReporter` (`ProblemQueue`: in memory, coalesced by kind and
  subject, bounded, never throws, depends on nothing); `ProblemJob` writes
  every 30 seconds, and every read of problems and shutting down flush first.
  Serving never waits on the database for it. The queue is a platform's,
  never a static.
- **Open, dismissed, resolved (owner)**. Open is counted (the dashboard, the
  mark beside Problems). Dismissed leaves the counts and stays dismissed while
  it recurs on any server or release, still recording what was seen; it still
  resolves itself once its cause heals, and a recurrence after that opens a new
  problem. Resolved is kept as it was closed; a recurrence opens a new one. At
  most one active (open or dismissed) per kind and subject
  (`ux_problems_active`).
- **What resolves (owner)**: its source recovering (a build, a demo, a job, a
  report); another version going online, the lambda taken offline, blocked or
  deleted - each with its reason; usage reports switched off; the operator,
  with a note. Secrets and data left behind only by the operator **(open)**.
  Deleting a lambda resolves and detaches its problems. Resolved problems are
  removed after 30 days.
- **Rolling updates (owner)**: a recovery heals a problem only where its
  server runs the release that saw it last or a newer one (`ReleaseOrder`); a
  release without a number counts as older than any. A notice that arrives
  after its problem was settled, or about a version no longer online, opens
  nothing (`ProblemRecords.StillTrueAsync`, reconciled after each write).
- **One writer**: every change of state goes through `ProblemRecords`, which
  tells each `IProblemObserver` once per transition (`ProblemLog` today).
  Notifications and owners' banners, when they come, subscribe there rather
  than to a source.
- A failed build of a version online is logged at error, in the lambda's log,
  with every diagnostic; warm-up ends naming what failed. Dismissing and
  resolving are logged in `OperationLog`.
- **Panel**: Operations → Problems, open first, narrowed by state, kind and
  lambda, each with its page; dismiss and resolve in a dialog with a note. The
  dashboard's notice names the first lambdas; a lambda's page shows its active
  problems first.

## The operator's panel

**(owner)** Sections in groups like the editor's (the kit's `Navigation`):
Dashboard and Assistant; Lambdas; Security; Operations; Platform. A new section joins the
group it belongs to; an empty group is hidden. A mark beside a section says what
waits there (`GET /admin/overview`, read as the operator moves, never on a
timer).

- **What is shown and what is done are kept apart (owner).** Information in
  cards; actions only in a section's header, a card titled as such (**Manage**)
  or a row's last cell. Each action that changes something confirms in a
  dialog first; a setting's switch or field is the exception. Notices lead to
  where something is decided. Built from `console/parts.tsx` and the kit's
  charts (`Chart`, `ui/Columns`, `ui/Ranked`); a dialog of a page that does
  more than confirm is a file of its own (`LambdaDialogs.tsx`).
- **The operator never opens the editor to see how a lambda is set up
  (owner)**: its page sums up every editor section, read only. A feature the
  editor gains gets its line there (`console/uses.tsx`) and a census count.
- **The operator's actions**: online, tier, domain, a capability allowed,
  declined or revoked, its own data allowance and daily agent query allowance,
  block, remove. Nothing that is the owner's (switching a capability on or
  off, data, analytics, showcase, source).
- **Capabilities are decided in two places (owner, #264)**: the rules per
  tier in Platform → Capabilities, a matrix of Allow, Ask and Deny per
  capability (Ask disabled where a tier has no owner to ask); and the
  requests in Lambdas → Requests, the pending first, then what was decided,
  each allowed, declined or revoked with a note the owner reads. A lambda's
  page lists every capability with its state, whether the code uses it, why
  it stands so and what it holds; a request waiting is a notice there and on
  the dashboard. Taking a grant away says that nothing is deleted.
- **The lambdas are listed in one place (owner)**: **All lambdas**, ordered
  by a heading pressed or the list of orders - requests and errors among
  them, ranked across every lambda before the page is cut. Other sections
  name a few and lead there; **Server** is about the machine.
- **For people, not callers (owner)**: no cards on the API or MCP in a
  section, and the guide shown rendered - what agents read is the
  reference's and the guide's own. The dashboard names the lambdas created
  today before what expires.
- **Dashboards are drawn from counts**, never a walk while a request waits
  (`ICensusService`; storage walked hourly by `StorageCensusJob`). Demos are
  counted and listed apart. Free space is read every time and warned about
  (`diskState`).
- English only.

## The operator's MCP endpoint

**(owner)** `/admin/mcp` covers everything the panel does and shows, for an
agent the operator runs, authenticated by the `X-Admin-Token` header as the
REST API is: 401, 403, 404 without a token. What only the operator does is
never on `/mcp`, where every agent would be shown it (`customize_installation`
left it after 0.8.0).

- **Put in front of the panel by the host**, as a concern
  (`AdminPanel.Create(platform).Add(OperatorMcp.Create(platform))`): it takes
  `/admin/mcp` and hands every other path to the panel as it came - a layout
  at `/admin` would redirect `/admin` first. Neither serves the other's
  content. Without a token `/admin/mcp` is not found rather than handed to the
  panel's pages. No browser origin is allowed.
- **The panel's actions and reads, nothing of the owner's**, through the same
  services, refusals and log lines (the operator's region of `OperationLog`) as
  the API's operator routes. A rule both doors need moves into the services.
  `EveryRouteOfTheOperatorsApiHasATool` maps every operator route to its tool:
  a new route gets its tool in the same change. Without one, and named there:
  the assistant's routes (an agent with these tools needs no other to use
  them).
- **No editor key in an answer but `read_editor_key`'s (owner)**: one lambda's,
  asked for by name, logged, to change its code with the tools that take it.
  Everywhere else lambdas are named by public key and keys are masked in log
  lines' paths.
- **Taken by a run of the assistant as well**, by the credential of the run
  (`OperatorAccess`), which every tool records as a step.
- **Bounded answers** (pages, the newest twenty, one file, a cursor, readings
  summed up), what strangers wrote said to be data in the instructions. A
  change takes what it names and leaves the rest.
- **Annotations**: reads `ReadOnly`; `Destructive` exactly what cannot be
  undone (deleting a lambda or a shared file, removing the guide section, a
  logo taken away).
