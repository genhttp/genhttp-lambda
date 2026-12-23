#!/usr/bin/env bash
#
# Starts the CLI inside the agent's container, with the flags and the tool
# lists builder.mjs gives a build, and prints the tools it says it loaded -
# failing if any of them is not one of the platform's MCP tools.
#
# Run this after changing CLAUDE_VERSION. The allowlist is enforced by the
# CLI, but some built-in tools are offered whatever the allowlist says, so
# builds load none (--tools "") and the denylist names them as well - and
# both are only known to hold for the version they were checked against.
#
# The CLI says which tools it loaded in the first line it writes, before it
# asks the model anything, so this stops it there: nothing is spent, and it
# works before the credentials are set.
#
# A run for the operator (operate.mjs) loads no built-in tool either, and is
# let into the operator's tools by the name of their server alone,
# mcp__operator - checked with 2.1.354, and to be checked again with another:
# its first call of one is refused where the CLI no longer takes such a rule.
#
# Run on genhttp.dev, against the runner deploy/cloud started. A build
# searches the web unless AGENT_SEARCH=false, which loads the CLI's own
# WebSearch as well; --no-search checks a runner that has it off.
set -euo pipefail

SEARCH=true

case "${1:-}" in
  --no-search) SEARCH=false; shift ;;
  --search) shift ;;
esac

SERVICE=${1:-agent}

COMPOSE=(docker compose -f "$(dirname "$(readlink -f "$0")")/../../deploy/cloud/docker-compose.yml")

echo "Asking the CLI in the agent's container which tools a build loads..."

"${COMPOSE[@]}" exec -T -e VERIFY_SEARCH="$SEARCH" "$SERVICE" node -e '
  const { spawn } = require("node:child_process");
  const fs = require("node:fs");
  const os = require("node:os");
  const path = require("node:path");

  // the lists as config.mjs has them: the names between the brackets
  const source = fs.readFileSync("/app/config.mjs", "utf8");
  const list = name => {
    const found = new RegExp(`export const ${name} = \\[([\\s\\S]*?)\\];`).exec(source);
    if (!found) throw new Error(`no ${name} in config.mjs`);
    return [...found[1].matchAll(/["\x27]([A-Za-z_][A-Za-z0-9_]*)["\x27]/g)].map(m => m[1]);
  };
  const search = process.env.VERIFY_SEARCH === "true";
  const deny = list("DENY").filter(t => !(search && t === "WebSearch"));
  const allow = [...new Set([...list("ALLOW"), ...list("CHANGE_ALLOW")])];

  const work = fs.mkdtempSync(path.join(os.tmpdir(), "verify-"));
  fs.writeFileSync(path.join(work, "mcp.json"),
    JSON.stringify({ mcpServers: { genhttp: { type: "http", url: process.env.AGENT_MCP_URL } } }));

  const child = spawn("claude", [
    "-p", "List every tool you can call.",
    "--mcp-config", "mcp.json", "--strict-mcp-config",
    "--model", "claude-haiku-5-5", "--effort", "low",
    "--permission-mode", "dontAsk", "--max-turns", "1",
    "--output-format", "stream-json", "--verbose",
    "--tools", search ? "WebSearch" : "",
    "--allowedTools", ...allow,
    "--disallowedTools", ...deny
  ], { cwd: work, stdio: ["ignore", "pipe", "inherit"] });

  let buffer = "";
  let seen = false;

  child.stdout.on("data", chunk => {
    buffer += chunk;
    let cut;
    while ((cut = buffer.indexOf("\n")) >= 0) {
      const line = buffer.slice(0, cut);
      buffer = buffer.slice(cut + 1);
      let event;
      try { event = JSON.parse(line); } catch { continue; }
      if (event.type !== "system" || event.subtype !== "init") continue;

      seen = true;
      child.kill();

      const tools = event.tools ?? [];
      // the platform'"'"'s MCP, the page fetch and hand-over beside it, and the
      // search where the runner searches
      const foreign = tools.filter(t => !t.startsWith("mcp__genhttp__") && t !== "mcp__web__fetch" && t !== "mcp__web__hand_over"
        && !(search && t === "WebSearch"));

      console.log(`CLI ${event.claude_code_version ?? "?"}, ${tools.length} tools loaded:`);
      for (const tool of tools) console.log(`  ${foreign.includes(tool) ? "!!" : "  "} ${tool}`);

      if (foreign.length > 0) {
        console.log(`\nNot the platform'"'"'s: ${foreign.join(", ")} - name them in DENY in builder.mjs and run this again.`);
        process.exitCode = 1;
      } else {
        console.log("\nOnly the platform'"'"'s MCP tools. The allowlist decides which of them a build may call.");
      }
    }
  });

  child.on("close", () => {
    fs.rmSync(work, { recursive: true, force: true });
    if (!seen) {
      console.log("The CLI ended before it said which tools it loaded.");
      process.exitCode = 1;
    }
  });
'

echo ""
echo "Asking the CLI in the agent's container which tools an app task loads..."

"${COMPOSE[@]}" exec -T "$SERVICE" node -e '
  const { spawn } = require("node:child_process");
  const fs = require("node:fs");
  const os = require("node:os");
  const path = require("node:path");

  const source = fs.readFileSync("/app/config.mjs", "utf8");
  const found = /export const DENY = \[([\s\S]*?)\];/.exec(source);
  if (!found) throw new Error("no DENY in config.mjs");
  const deny = [...found[1].matchAll(/["\x27]([A-Za-z_][A-Za-z0-9_]*)["\x27]/g)].map(m => m[1]);

  const work = fs.mkdtempSync(path.join(os.tmpdir(), "verify-task-"));
  fs.writeFileSync(path.join(work, "mcp.json"), JSON.stringify({
    mcpServers: {
      task: { type: "stdio", command: "node", args: ["/app/task-mcp.mjs"], env: { PATH: process.env.PATH } }
    }
  }));

  const child = spawn("claude", [
    "-p", "List every tool you can call.",
    "--mcp-config", "mcp.json", "--strict-mcp-config",
    "--model", "claude-haiku-5-5", "--effort", "low",
    "--permission-mode", "dontAsk", "--max-turns", "1",
    "--output-format", "stream-json", "--verbose",
    "--tools", "",
    "--allowedTools", "mcp__task__return_object", "mcp__task__return_file",
    "--disallowedTools", ...deny
  ], { cwd: work, stdio: ["ignore", "pipe", "inherit"] });

  let buffer = "";
  let seen = false;

  child.stdout.on("data", chunk => {
    buffer += chunk;
    let cut;
    while ((cut = buffer.indexOf("\n")) >= 0) {
      const line = buffer.slice(0, cut);
      buffer = buffer.slice(cut + 1);
      let event;
      try { event = JSON.parse(line); } catch { continue; }
      if (event.type !== "system" || event.subtype !== "init") continue;

      seen = true;
      child.kill();

      const tools = event.tools ?? [];
      const foreign = tools.filter(t => !t.startsWith("mcp__task__"));

      console.log(`Task CLI ${event.claude_code_version ?? "?"}, ${tools.length} tools loaded:`);
      for (const tool of tools) console.log(`  ${foreign.includes(tool) ? "!!" : "  "} ${tool}`);

      if (foreign.length > 0) {
        console.log(`\nUnexpected tools in app task container: ${foreign.join(", ")} - name them in DENY in config.mjs.`);
        process.exitCode = 1;
      } else {
        console.log("\nOnly task MCP tools loaded (zero built-in, web, or platform tools).");
      }
    }
  });

  child.on("close", () => {
    fs.rmSync(work, { recursive: true, force: true });
    if (!seen) {
      console.log("The task CLI ended before it said which tools it loaded.");
      process.exitCode = 1;
    }
  });
'
