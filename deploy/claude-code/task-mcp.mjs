/*
 * Self-contained stdio MCP server running inside a throwaway app-task container.
 *
 * Gives the model controlled access to the task's own input attachments and
 * structured/file outputs without granting shell, host filesystem, platform
 * MCP, or network access. All inputs come from /work/task-manifest.json written
 * by task-entry.mjs before the CLI starts.
 */

import { readFileSync } from 'node:fs';
import { createInterface } from 'node:readline';

const MAX_OUTPUT_FILES = 10;
const MAX_OUTPUT_FILE_BYTES = 10 * 1024 * 1024;
const MAX_TOTAL_OUTPUT_BYTES = 25 * 1024 * 1024;
const IMAGE_TYPES = new Set(['image/png', 'image/jpeg', 'image/gif', 'image/webp']);

/** Lightweight JSON Schema validator covering the constructs generated for C# DTOs. */
export function validateSchema(value, schema, path = '$') {
  if (!schema || typeof schema !== 'object') return null;

  if (Array.isArray(schema.anyOf) && schema.anyOf.length > 0) {
    const errors = schema.anyOf.map(branch => validateSchema(value, branch, path));
    if (errors.every(e => e !== null)) return errors[0];
    return null;
  }

  if (Array.isArray(schema.oneOf) && schema.oneOf.length > 0) {
    const matches = schema.oneOf.filter(branch => validateSchema(value, branch, path) === null);
    if (matches.length !== 1) return `${path}: value did not match expected schema branch`;
    return null;
  }

  if (schema.enum && Array.isArray(schema.enum)) {
    if (!schema.enum.some(allowed => JSON.stringify(allowed) === JSON.stringify(value))) {
      return `${path}: value must be one of ${JSON.stringify(schema.enum)}`;
    }
  }

  if (schema.type !== undefined) {
    const allowedTypes = Array.isArray(schema.type) ? schema.type : [schema.type];
    const actual = value === null ? 'null'
      : Array.isArray(value) ? 'array'
      : typeof value === 'number' && Number.isInteger(value) ? 'integer'
      : typeof value;

    const matchesType = allowedTypes.some(t => t === actual || (t === 'number' && actual === 'integer'));

    if (!matchesType) {
      return `${path}: expected ${allowedTypes.join(' or ')}, got ${actual}`;
    }
  }

  if (value === null || value === undefined) return null;

  if (typeof value === 'string') {
    if (typeof schema.minLength === 'number' && value.length < schema.minLength) {
      return `${path}: string shorter than minimum length ${schema.minLength}`;
    }
    if (typeof schema.maxLength === 'number' && value.length > schema.maxLength) {
      return `${path}: string longer than maximum length ${schema.maxLength}`;
    }
  }

  if (typeof value === 'number') {
    if (typeof schema.minimum === 'number' && value < schema.minimum) {
      return `${path}: number below minimum ${schema.minimum}`;
    }
    if (typeof schema.maximum === 'number' && value > schema.maximum) {
      return `${path}: number above maximum ${schema.maximum}`;
    }
  }

  if (Array.isArray(value) && schema.items) {
    for (let i = 0; i < value.length; i++) {
      const err = validateSchema(value[i], schema.items, `${path}[${i}]`);
      if (err) return err;
    }
  }

  if (typeof value === 'object' && !Array.isArray(value)) {
    const props = schema.properties && typeof schema.properties === 'object' ? schema.properties : null;

    if (Array.isArray(schema.required)) {
      const keysLower = new Set(Object.keys(value).map(k => k.toLowerCase()));
      for (const req of schema.required) {
        if (!Object.hasOwn(value, req) && !keysLower.has(String(req).toLowerCase())) {
          return `${path}: missing required property '${req}'`;
        }
      }
    }

    if (props) {
      const byLower = new Map(Object.entries(props).map(([k, v]) => [k.toLowerCase(), v]));
      for (const [key, propValue] of Object.entries(value)) {
        const sub = Object.hasOwn(props, key) ? props[key] : byLower.get(key.toLowerCase());
        if (sub) {
          const err = validateSchema(propValue, sub, `${path}.${key}`);
          if (err) return err;
        } else if (schema.additionalProperties === false) {
          return `${path}: unexpected property '${key}'`;
        }
      }
    }
  }

  return null;
}

/** Validates output file metadata and computes decoded bytes. */
export function validateOutputFile(input, state) {
  const name = typeof input?.name === 'string' ? input.name.trim() : '';

  if (!name || name.length > 120 || /[/\\]|\.\.|[\r\n\0]/.test(name)) {
    return { error: 'File name must be a plain filename without paths or control characters (max 120 chars).' };
  }

  const mediaType = typeof input?.mediaType === 'string' ? input.mediaType.trim() : '';

  if (!/^[a-z0-9.+-]+\/[a-z0-9.+-]+$/i.test(mediaType)) {
    return { error: 'mediaType must be a valid MIME type such as text/plain, text/csv, or image/svg+xml.' };
  }

  let bytes;

  if (typeof input?.contentBase64 === 'string') {
    bytes = Buffer.from(input.contentBase64, 'base64');
  } else if (typeof input?.contentText === 'string') {
    bytes = Buffer.from(input.contentText, 'utf8');
  } else {
    return { error: 'Provide either contentText (for text/UTF-8 files) or contentBase64 (for binary files).' };
  }

  if (bytes.length > MAX_OUTPUT_FILE_BYTES) {
    return { error: `File exceeds the ${MAX_OUTPUT_FILE_BYTES} byte per-file limit.` };
  }

  if (state.files >= MAX_OUTPUT_FILES) {
    return { error: `At most ${MAX_OUTPUT_FILES} output files may be returned in one task.` };
  }

  if (state.totalBytes + bytes.length > MAX_TOTAL_OUTPUT_BYTES) {
    return { error: `Total output file size exceeds the ${MAX_TOTAL_OUTPUT_BYTES} byte limit.` };
  }

  state.files += 1;
  state.totalBytes += bytes.length;

  return { ok: true, name, mediaType, bytes: bytes.length };
}

function runServer() {
  let manifest = { attachments: [], outputSchema: null };

  try {
    manifest = JSON.parse(readFileSync('/work/task-manifest.json', 'utf8'));
  } catch { /* empty manifest */ }

  const attachments = Array.isArray(manifest.attachments) ? manifest.attachments : [];
  let parsedSchema = null;

  if (typeof manifest.outputSchema === 'string' && manifest.outputSchema.trim()) {
    try { parsedSchema = JSON.parse(manifest.outputSchema); } catch { parsedSchema = null; }
  }

  const outputState = { files: 0, totalBytes: 0 };

  const tools = [
    ...(attachments.length > 0 ? [{
      name: 'read_attachment',
      description: 'Reads one of the input attachments provided with this task by name.',
      inputSchema: {
        type: 'object',
        properties: {
          name: { type: 'string', description: 'Exact attachment name from the attachment list.' }
        },
        required: ['name']
      }
    }] : []),
    {
      name: 'return_object',
      description: 'Returns a structured JSON object as part of the task result. Required when an output schema is specified.',
      inputSchema: {
        type: 'object',
        properties: {
          value: { description: 'Structured JSON value matching the requested schema (if any).' },
          name: { type: 'string', description: 'Optional logical name for this object.' }
        },
        required: ['value']
      }
    },
    {
      name: 'return_file',
      description: 'Returns a generated file (text or binary) as part of the task result.',
      inputSchema: {
        type: 'object',
        properties: {
          name: { type: 'string', description: 'Plain file name without directories (for example report.csv).' },
          mediaType: { type: 'string', description: 'MIME media type (for example text/csv or image/svg+xml).' },
          contentText: { type: 'string', description: 'UTF-8 text content of the file.' },
          contentBase64: { type: 'string', description: 'Base64-encoded bytes for binary files.' },
          description: { type: 'string', description: 'Optional short description of the file.' }
        },
        required: ['name', 'mediaType']
      }
    }
  ];

  const write = msg => process.stdout.write(`${JSON.stringify(msg)}\n`);

  const rl = createInterface({ input: process.stdin, crlfDelay: Infinity });

  rl.on('line', line => {
    if (!line.trim()) return;

    let req;
    try { req = JSON.parse(line); } catch { return; }

    if (req.id === undefined) return; // JSON-RPC notification

    const ok = result => write({ jsonrpc: '2.0', id: req.id, result });
    const fail = (code, message) => write({ jsonrpc: '2.0', id: req.id, error: { code, message } });

    if (req.method === 'initialize') {
      return ok({
        protocolVersion: '2024-11-05',
        capabilities: { tools: {} },
        serverInfo: { name: 'genhttp-task', version: '1.0.0' }
      });
    }

    if (req.method === 'tools/list') {
      return ok({ tools });
    }

    if (req.method === 'tools/call') {
      const name = req.params?.name;
      const args = req.params?.arguments ?? {};

      if (name === 'read_attachment') {
        const wanted = typeof args.name === 'string' ? args.name : '';
        const found = attachments.find(a => a.name === wanted);

        if (!found) {
          return ok({
            isError: true,
            content: [{ type: 'text', text: `No attachment named '${wanted}'. Available: ${attachments.map(a => a.name).join(', ')}` }]
          });
        }

        if (IMAGE_TYPES.has(found.mediaType.toLowerCase())) {
          return ok({
            content: [
              { type: 'image', data: found.content, mimeType: found.mediaType },
              { type: 'text', text: `Image attachment '${found.name}' (${found.mediaType}).` }
            ]
          });
        }

        const buf = Buffer.from(found.content, 'base64');

        if (found.mediaType.startsWith('text/') || found.mediaType === 'application/json' || found.mediaType.endsWith('+json') || found.mediaType.endsWith('+xml')) {
          return ok({
            content: [{ type: 'text', text: buf.toString('utf8') }]
          });
        }

        return ok({
          content: [{ type: 'text', text: `Binary attachment '${found.name}' (${found.mediaType}, ${buf.length} bytes, base64): ${found.content.slice(0, 65536)}` }]
        });
      }

      if (name === 'return_object') {
        if (!Object.hasOwn(args, 'value') || args.value === undefined) {
          return ok({ isError: true, content: [{ type: 'text', text: 'Missing required parameter: value.' }] });
        }

        if (parsedSchema) {
          const err = validateSchema(args.value, parsedSchema);
          if (err) {
            return ok({ isError: true, content: [{ type: 'text', text: `Schema validation failed: ${err}. Fix the value and call return_object again.` }] });
          }
        }

        return ok({ content: [{ type: 'text', text: JSON.stringify({ ok: true }) }] });
      }

      if (name === 'return_file') {
        const checked = validateOutputFile(args, outputState);
        if (!checked.ok) {
          return ok({ isError: true, content: [{ type: 'text', text: checked.error }] });
        }

        return ok({ content: [{ type: 'text', text: JSON.stringify({ ok: true, name: checked.name, bytes: checked.bytes }) }] });
      }

      return fail(-32601, `Unknown tool: ${name}`);
    }

    return fail(-32601, `Unsupported method: ${req.method}`);
  });
}

if (import.meta.url === `file://${process.argv[1]}`) {
  runServer();
}
