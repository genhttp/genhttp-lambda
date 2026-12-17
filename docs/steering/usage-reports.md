# Usage reports

Read whole before changing what the community edition reports (`Services/UsageReports`, `docs/telemetry.md`) or the collector, the lambda `telemetry`. Part of the steering: the rules of [CLAUDE.md](../../CLAUDE.md) hold here too, and so do its marks - **(owner)** decided by the owner, not changed without asking; **(open)** chosen with the owner, open to change.

## Usage reports (community only)

**(owner)** Once a day (`Services/UsageReports`), on by default, off with
`LAMBDA_USAGE_REPORTS=false` or `DO_NOT_TRACK`. Neither hidden nor pushed:
documented like any feature (`docs/telemetry.md`, the docs, the reference, a
startup line, the panel's **Usage report** with the last report), never a
banner or prompt.

- **How an installation runs, never what it runs**: version, machine, which
  options are on (switches, never values), counts and sums over lambdas - no
  key, domain, title, code, record, secret, visitor, address, and **not the
  installation's address (owner)**. Demos are not counted. It says whether an
  installation is branded and its profile, never as what or whose, how many
  files it shares, never which, and the agent's runs by option and time, never
  what they were about.
- A new field keeps to that, is added rather than renamed, and is described in
  `docs/telemetry.md`. It never delays startup or a request: a background job,
  one attempt a day with a time limit, one warning when it fails, and a problem
  for the operator (`usage-report`) until a report arrives or reports are
  switched off - in the panel's Problems, not a banner.
- The cloud sends none. The collector is the lambda `telemetry` on genhttp.dev;
  keep its front page, `docs/telemetry.md` and the code saying the same.

## Development sends none

**(owner)** An installation started for development - by hand, by an agent, to
look at a page, take screenshots or try a runner - is started with
`LAMBDA_USAGE_REPORTS=false`, every time. Starting one is fine; reporting is
not: the first report goes out right after start, and every scratch data
directory is an installation of its own to the collector, counted as though
somebody ran it. The same holds for a container (`docker run -e
LAMBDA_USAGE_REPORTS=false`) and a compose file used for trying things out.
The tests send none (the fixture is composed like the cloud), so this is about
what is started outside them.
