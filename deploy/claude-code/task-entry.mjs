/*
 * Entrypoint inside a throwaway app-task container.
 *
 * Reads the task payload from stdin (avoiding shell interpolation, process-list
 * leaks, host bind mounts, and Linux environment-size limits for attachments),
 * writes the manifest and strict stdio MCP config into the container's /work
 * tmpfs, and execs the Claude CLI with the forwarded lockdown flags.
 */

import { writeFileSync } from 'node:fs';
import { spawn } from 'node:child_process';

const chunks = [];

for await (const chunk of process.stdin) {
  chunks.push(chunk);
}

const payload = JSON.parse(Buffer.concat(chunks).toString('utf8'));

writeFileSync('/work/task-manifest.json', JSON.stringify({
  attachments: payload.attachments ?? [],
  outputSchema: payload.outputSchema ?? null
}), { mode: 0o600 });

// Strip API credentials from the stdio MCP child's environment so only the CLI
// itself talks to the model API.
const mcpConfig = {
  mcpServers: {
    task: {
      type: 'stdio',
      command: 'node',
      args: ['/app/task-mcp.mjs'],
      env: { PATH: process.env.PATH ?? '/usr/local/bin:/usr/bin:/bin' }
    }
  }
};

writeFileSync('/work/mcp.json', JSON.stringify(mcpConfig), { mode: 0o600 });

const cliArgs = [
  '-p', String(payload.prompt ?? ''),
  '--system-prompt', String(payload.systemPrompt ?? ''),
  '--mcp-config', '/work/mcp.json',
  ...process.argv.slice(2)
];

const child = spawn('claude', cliArgs, {
  cwd: '/work',
  stdio: ['ignore', 'inherit', 'inherit']
});

for (const sig of ['SIGTERM', 'SIGINT']) {
  process.on(sig, () => {
    try { child.kill(sig); } catch { /* ignore */ }
  });
}

child.on('error', err => {
  process.stderr.write(`Failed to start claude: ${err.message}\n`);
  process.exit(1);
});

child.on('close', (code, signal) => {
  if (signal) process.exit(128);
  process.exit(code ?? 1);
});
