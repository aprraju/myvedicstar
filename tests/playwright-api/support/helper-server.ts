import { createServer } from 'node:http';

import type { LocalIssuer, LocalPostgres } from '@aprraju/api-test-kit';

import { HELPER_URL } from './target.ts';

/** At this latitude the stand-in for MyVedicDay is out of order. */
export const DAY_FAILS_AT = 12.34;

/**
 * Runs beside a local API. It answers the two MyVedicDay routes that MyVedicStar calls, so that nothing reaches the
 * real one, and gives the tests what only the setup process has: tokens, and what is in the quiet API's database.
 */
export async function startHelperServer(
  issuer: LocalIssuer,
  postgres: LocalPostgres,
  databases: { main: string; quiet: string },
) {
  const answer = (url: URL): unknown => {
    switch (url.pathname) {
      case '/api/v1/traditions':
        return { traditions: [{ key: 'telugu' }, { key: 'tamil' }] };
      case '/api/v1/locations/timezone':
        return Number(url.searchParams.get('latitude')) === DAY_FAILS_AT
          ? undefined
          : { timeZone: Number(url.searchParams.get('longitude')) > 0 ? 'Asia/Kolkata' : 'America/Chicago' };
      case '/qa/token':
        return issuer.token(JSON.parse(url.searchParams.get('claims')!) as Record<string, unknown>);
      case '/qa/tables':
        return tables();
      case '/qa/mentions':
        return mentions(url.searchParams.get('id')!);
      default:
        return undefined;
    }
  };

  const { main, quiet } = databases;
  const tableNames = (database: string) =>
    postgres.query(
      database,
      `select format('%I.%I', schemaname, tablename) from pg_tables where schemaname like 'myvedicstar%' order by 1`,
    );

  /** The tables of the main API's database, without its cache, that have a row with this ID. */
  const mentions = (id: string) => {
    if (!/^[0-9a-f-]{36}$/.test(id)) throw new Error('Not an ID.');
    const names = tableNames(main).filter((name) => name !== 'myvedicstar.cache_entries');
    const found = names.map(
      (name) => `select '${name}' where exists (select from ${name} t where t::text like '%${id}%')`,
    );
    return postgres.query(main, `${found.join(' union all ')} order by 1`);
  };

  /** A fingerprint of each table's rows. */
  const tables = () => {
    const names = tableNames(quiet);
    const rows = names.map(
      (name) =>
        `select '${name}', count(*), coalesce(md5(string_agg(t::text, '|' order by t::text)), '') from ${name} t`,
    );
    return postgres.query(quiet, rows.join(' union all '));
  };

  const server = createServer((request, response) => {
    const body = answer(new URL(request.url!, HELPER_URL));
    response.setHeader('content-type', 'application/json');
    response.writeHead(body === undefined ? 503 : 200).end(JSON.stringify(body ?? {}));
  });
  await new Promise<void>((resolve, reject) => {
    server.once('error', reject);
    server.listen(Number(new URL(HELPER_URL).port), '127.0.0.1', resolve);
  });
  return () => {
    server.closeAllConnections();
    server.close();
  };
}
