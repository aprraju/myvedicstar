#!/usr/bin/env node
// Checks .NET project references and controllers against the architecture standards. No dependencies.
import { existsSync, readdirSync, readFileSync, statSync } from 'node:fs';
import { basename, join, relative, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';

const SKIP = new Set(['bin', 'obj', 'node_modules', '.git', 'packages']);
const LAYERS = { api: 'API', business: 'Business', data: 'Data', integration: 'Integration', shared: 'Shared', calculation: 'Calculation' };
const CROSS_CUTTING = /\.(Common|Infrastructure|Shared)(\.|$)/;

function walk(dir, match, found = []) {
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    if (entry.isDirectory()) { if (!SKIP.has(entry.name)) walk(join(dir, entry.name), match, found); }
    else if (match(entry.name)) found.push(join(dir, entry.name));
  }
  return found;
}

/** `Product.Module.Layer` → its parts. Projects without a known layer suffix have no layer. */
export function describe(name) {
  const parts = name.split('.');
  const layer = LAYERS[parts.at(-1).toLowerCase()] ?? null;
  return { name, layer, module: layer && parts.length >= 3 ? parts.slice(0, -1).join('.') : null, isTest: /(^|\.)(Unit|Integration)?Tests?(\.|$)/i.test(name) || /UnitTests$/i.test(name) };
}

/** Rules for one project reference. Returns null when the reference is allowed. */
export function checkReference(from, to) {
  if (from.isTest || !from.layer) return null;
  if (from.layer === 'Business' && ['Data', 'Integration', 'API'].includes(to.layer) && !CROSS_CUTTING.test(to.name))
    return ['blocker', 'A3', 'architecture 3.5', `Business must not reference ${to.layer}`];
  if (['Data', 'Integration'].includes(from.layer) && to.layer === 'API')
    return ['blocker', 'A4', 'architecture 3.5', `${from.layer} must not reference API`];
  if (from.layer === 'Shared' && to.layer && to.layer !== 'Shared')
    return ['blocker', 'A3', 'architecture 3.3.5', `Shared must not reference ${to.layer}`];
  if (from.layer === 'Calculation' && ['API', 'Data', 'Integration', 'Business'].includes(to.layer))
    return ['blocker', 'A8', 'caching 9', `Calculation must not reference ${to.layer}`];
  if (from.layer === 'API' && ['Data', 'Integration', 'Calculation'].includes(to.layer))
    return ['blocker', 'A1', 'architecture 3.5', `API must not reference ${to.layer}; compose in the composition root`];
  if (from.module && to.module && from.module !== to.module && to.layer !== 'Shared' && !CROSS_CUTTING.test(to.name))
    return ['major', 'A5', 'architecture 3.6', 'Cross-module reference. Confirm it uses only an intentional public contract'];
  return null;
}

const CONTROLLER_RULES = [
  [/\bDbContext\b|\b\w+DbContext\b/, 'uses a DbContext'],
  [/\bI\w*Repository\b/, 'uses a repository'],
  [/\bI(Memory|Distributed)Cache\b|\bHybridCache\b|\bICacheStore\b/, 'uses the cache directly'],
  [/\bHttpClient\b|\bIHttpClientFactory\b/, 'calls an external system directly'],
];

const stripComments = (text) => text.replace(/\/\*[\s\S]*?\*\//g, (m) => m.replace(/[^\n]/g, ' ')).replace(/\/\/.*$/gm, '');

export function analyse(root, compositionRoots = []) {
  const findings = [];
  const files = walk(root, (n) => n.endsWith('.csproj'));
  const graph = new Map();
  const add = (severity, check, rule, where, what) => findings.push({ severity, check, rule, where, what });

  for (const file of files) {
    const from = describe(basename(file, '.csproj'));
    const where = relative(root, file);
    const lines = readFileSync(file, 'utf8').split('\n');
    const targets = [];
    lines.forEach((line, i) => {
      const m = /<ProjectReference\s+[^>]*Include="([^"]+)"/.exec(line);
      if (!m) return;
      const to = describe(basename(m[1].replaceAll('\\', '/'), '.csproj'));
      targets.push(to.name);
      if (compositionRoots.includes(from.name)) return;
      const hit = checkReference(from, to);
      if (hit) add(hit[0], hit[1], hit[2], `${where}:${i + 1}`, `${hit[3]} (${from.name} → ${to.name})`);
    });
    graph.set(from.name, targets);
    if (/\.(Dtos?|Exceptions?|Facades?)$/i.test(from.name))
      add('blocker', 'A7', 'architecture 3.3.5', where, 'Separate DTO, Exceptions and Facade projects are not allowed');
  }

  const state = new Map();
  const visit = (node, path) => {
    if (state.get(node) === 'done') return;
    if (state.get(node) === 'open') { add('blocker', 'A3', 'architecture 3.5', node, `Circular reference: ${[...path.slice(path.indexOf(node)), node].join(' → ')}`); return; }
    state.set(node, 'open');
    for (const next of graph.get(node) ?? []) visit(next, [...path, node]);
    state.set(node, 'done');
  };
  for (const node of graph.keys()) visit(node, []);

  for (const file of walk(root, (n) => n.endsWith('Controller.cs'))) {
    if (/[\\/]tests?[\\/]/i.test(relative(root, file))) continue;
    const lines = stripComments(readFileSync(file, 'utf8')).split('\n');
    for (const [pattern, what] of CONTROLLER_RULES) {
      const i = lines.findIndex((l) => pattern.test(l));
      if (i >= 0) add('blocker', 'A1', 'api 2.2', `${relative(root, file)}:${i + 1}`, `Controller ${what}`);
    }
  }
  return { projects: files.length, findings };
}

function main(argv) {
  const roots = [], positional = [];
  let json = false;
  for (let i = 0; i < argv.length; i++) {
    if (argv[i] === '--json') json = true;
    else if (argv[i] === '--composition-root') roots.push(argv[++i]);
    else positional.push(argv[i]);
  }
  const root = resolve(positional[0] ?? '.');
  if (!existsSync(root) || !statSync(root).isDirectory()) { console.error(`Not a directory: ${root}`); return 2; }
  const result = analyse(root, roots);
  if (result.projects === 0) { console.error(`No .csproj files found in ${root}`); return 2; }
  if (json) console.log(JSON.stringify(result, null, 2));
  else {
    for (const f of result.findings) console.log(`${f.severity.toUpperCase().padEnd(8)}${f.check.padEnd(5)}${f.where}\n        ${f.what} [${f.rule}]`);
    console.log(`\n${result.projects} projects checked, ${result.findings.length} findings.`);
  }
  return result.findings.some((f) => f.severity === 'blocker') ? 1 : 0;
}

if (process.argv[1] && import.meta.url === pathToFileURL(resolve(process.argv[1])).href) process.exitCode = main(process.argv.slice(2));
