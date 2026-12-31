# Docker images, backups and releases

Read whole before changing a Dockerfile (`Hosts/*/Dockerfile`, `deploy/claude-code`), `deploy/cloud`, the health check (`HealthProbe`) or the workflows (`.github/workflows`). Part of the steering: the rules of [CLAUDE.md](../../CLAUDE.md) hold here too, and so do its marks - **(owner)** decided by the owner, not changed without asking; **(open)** chosen with the owner, open to change.

- **Docker**: a Dockerfile per host (`Hosts/<host>/Dockerfile`, built from the
  root). **The community image runs on GenHTTP's internal engine (owner)**:
  io_uring is blocked by container runtimes' default seccomp profile. **Both
  host images are chiseled (owner)** (`aspnet:11.0-resolute-chiseled-extra`):
  no shell, so the health check is the host's own binary (`--health`,
  `HealthProbe`), and what a shell would make is made in a stage before; the
  user stays uid and gid 1001 (the volumes and certificates of installations
  from before), `/app` belongs to root. **The server is published per
  architecture** (`-a $TARGETARCH`, on `$BUILDPLATFORM`), never portable: it is
  started by its own executable, which runs on one architecture only - the
  portable build put an x64 one into the arm64 image, which did not start, until
  0.16 - and a portable build carries the native libraries of thirty platforms.
  **Few layers**: what an image adds is laid out with its owners in a stage
  (`rootfs`) and copied in once, never owned again after copying; the agent's
  modules are one `COPY`, each named; a layer for each reason to change,
  least-changing first, and an `ARG` declared just above the step that uses it,
  so a new CLI version rebuilds nothing beneath it. The
  cloud's operations are in `deploy/cloud`, so the root holds nothing only
  genhttp.dev needs. **Backed up nightly to a Nextcloud with restic (open)**
  (`deploy/cloud/backup.sh`), encrypted before it leaves, while the server
  runs: databases by SQLite's online backup, never copied as files and never
  by stopping the server; `secrets.key` and the repository's password kept
  apart from both. `.github/workflows/release.yml` publishes `genhttp/lambda`
  and `genhttp/lambda-agent` (amd64, arm64) to Docker Hub and all composable
  `GenHTTP.Lambda.*` NuGet packages (using NuGet Trusted Publishing via
  `NuGet/login@v1` under the `production` environment) on a `v*` tag or by hand
  only. **No image is built under emulation**: the agent's, whose steps run in
  the image itself, is built on a runner of each architecture and tagged once
  both are there - emulated, npm died of an illegal instruction in the release of
  0.22.0 - and `build.yml` builds it the same way, so a release is not the first
  to. The agent's image is Claude Code's (`deploy/claude-code`;
  `docker/claude-code` until 0.14, `docker/agent` until 0.13): another agent
  system gets a folder of its own, and another provider for Claude Code is
  configuration of this one, never an image. Image names are what installations
  pull, so they stay when a folder moves.

- **The cloud serves HTTP/1.1 and HTTP/2 (open)** (`LAMBDA_HTTP_PROTOCOLS` in
  `deploy/cloud`, the switch back without a release). HTTP/3 is ready - the
  UDP port published, `Alt-Svc` sent where it is served - and stays off until
  Chromium's requests are served over it (they failed with `H3_ID_ERROR`,
  ioxide #717) and GenHTTP hands the platform an HTTP/3 request's client
  address: blocked addresses, the rate limit and the visitors depend on it.

- **Ioxide's timeouts are the engine's own (owner)**: `CreateIoxide` sets
  none, so a connection waiting two minutes for its client is closed
  (GenHTTP 11.5). Idle websockets and event streams outlive it by GenHTTP's
  keep-alive, not by a longer timeout.

- **CI and SonarCloud**: `build.yml` hands the tests' coverage (coverlet) and
  an analysis to SonarCloud (project `GenHTTP.Lambda`, organization
  `kaliumhexacyanoferrat`, the README's badge) where the `SONAR_TOKEN` secret
  is there - not for a fork's pull request. The scanner turns
  `TreatWarningsAsErrors` off for the build it wraps, so the plain build
  before it stays the gate: never merge the two. **The quality gate
  `GenHTTP Lambda` (owner)** - no new issue, every new security hotspot
  reviewed, 80% of new code covered - is checked by the job `Quality gate` on
  pull requests only (on main the gate judges all since the last version), and
  nothing depends on it, so a pull request below it shows red and the images
  still build: whether it is merged is the owner's to decide. Coverage is
  that of the .NET tests; `Frontend`, `deploy`, `docs` and `Testing` are
  analyzed but not counted. Coverage is that of lines and conditions together
  **(owner)**, though an `await` inside `await using` counts branches nobody
  wrote. CA1873 is off **(owner)** (`Directory.Build.props`): every log call
  with arguments trips it, and every change logs.

## Engines

A host starts on GenHTTP's internal engine, which runs anywhere; Ioxide
(`LAMBDA_ENGINE=ioxide`) needs Linux and io_uring, and
is never fallen back to.
