import { createServer } from 'node:http';

import type { LocalIssuer, LocalPostgres } from '@aprraju/api-test-kit';

import { HELPER_URL } from './target.ts';

/** At this latitude the stand-in for MyVedicDay is out of order. */
export const DAY_FAILS_AT = 12.34;

/**
 * Runs beside a local API. It answers the two MyVedicDay routes that MyVedicStar calls, so that nothing reaches the
 * real one, and gives the tests what only the setup process has: tokens, and what is in the quiet API's database.
 */
export async function startHelperServer(issuer: LocalIssuer, postgres: LocalPostgres, quiet: string) {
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
      default:
        return undefined;
    }
  };

  /** A fingerprint of each table's rows. */
  const tables = () => {
    const names = postgres.query(
      quiet,
      `select format('%I.%I', schemaname, tablename) from pg_tables where schemaname like 'myvedicstar%' order by 1`,
    );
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
