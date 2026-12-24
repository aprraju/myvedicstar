import { execFileSync } from 'node:child_process';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const repository = fileURLToPath(new URL('../../..', import.meta.url));

/**
 * Writes the SQL that production's migrator applies: the modules of `build-migrator.ps1`, in its order. The API itself
 * only migrates two of them. `QA_MIGRATIONS_SQL` is a file made earlier.
 */
export function migrationSql(output: string): string {
  if (process.env.QA_MIGRATIONS_SQL) return process.env.QA_MIGRATIONS_SQL;
  const script = readFileSync(join(repository, 'deploy/scripts/build-migrator.ps1'), 'utf8');
  const list = /foreach \(\$domain in ([^)]+)\)/.exec(script)?.[1] ?? '';
  const modules = [...list.matchAll(/'(\w+)'/g)].map((match) => match[1]!);
  if (modules.length === 0) throw new Error('No modules were found in deploy/scripts/build-migrator.ps1.');

  mkdirSync(output, { recursive: true });
  const parts = modules.map((module) => {
    const project = join(repository, `src/MyVedicStar.${module}.Data/MyVedicStar.${module}.Data.csproj`);
    const file = join(output, `${module}.sql`);
    execFileSync(
      'dotnet',
      [
        ...['ef', 'migrations', 'script', '--idempotent', '--project', project],
        ...['--configuration', 'Release', '--output', file],
      ],
      { stdio: ['ignore', 'ignore', 'inherit'] },
    );
    return readFileSync(file, 'utf8').replace(/^\uFEFF/, '');
  });
  const all = join(output, 'migrations.sql');
  writeFileSync(all, parts.join('\n'));
  return all;
}
