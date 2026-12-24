import { spawnSync } from 'node:child_process';
import { createRequire } from 'node:module';

/** `node support/with-target.ts local [playwright options]`: sets QA_TARGET the same way on every system. */
const [target, ...options] = process.argv.slice(2);
if (target !== 'live' && target !== 'local') throw new Error('Say which target: "live" or "local".');
const cli = createRequire(import.meta.url).resolve('@playwright/test/cli');
const result = spawnSync(process.execPath, [cli, 'test', ...options], {
  stdio: 'inherit',
  env: { ...process.env, QA_TARGET: target },
});
process.exit(result.status ?? 1);
