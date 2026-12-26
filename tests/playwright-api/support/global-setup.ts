import { randomUUID } from 'node:crypto';
import { mkdirSync, rmSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { buildDotnet, closeAll, startLocalApi, startLocalIssuer, startPostgres } from '@aprraju/api-test-kit';
import type { FullConfig } from '@playwright/test';

import { startHelperServer } from './helper-server.ts';
import { migrationSql } from './migrations.ts';
import { HELPER_URL, LIVE_STATE, POSTGRES_PORT, quiet, RESULTS, target } from './target.ts';

/** Local runs: starts two APIs on a throwaway database and sign-in service. Live runs start nothing. */
export default async function globalSetup(config: FullConfig) {
  mkdirSync(RESULTS, { recursive: true });
  if (target.name === 'live') {
    if (config.workers > 1)
      throw new Error('A live run needs one worker, or its request limits do not hold.');
    rmSync(LIVE_STATE, { force: true });
    return;
  }

  const undo: (() => unknown)[] = [];
  const cleanUp = () => closeAll(undo);
  try {
    const project = fileURLToPath(
      new URL('../../../src/MyVedicStar.API/MyVedicStar.API.csproj', import.meta.url),
    );
    const dll =
      process.env.QA_API_DLL ?? join(buildDotnet(project, join(RESULTS, 'api')), 'MyVedicStar.API.dll');
    const sql = migrationSql(join(RESULTS, 'migrations'));

    const issuer = await startLocalIssuer();
    undo.push(() => issuer.close());
    const postgres = startPostgres(POSTGRES_PORT);
    undo.push(() => postgres.stop());
    postgres.createDatabase('prepared');
    postgres.query('prepared', `\\i '${sql}'`);
    undo.push(await startHelperServer(issuer, postgres, { main: 'api', quiet: 'quiet' }));

    const now = Math.floor(Date.now() / 1000);
    const tokens = {
      expired: issuer.token({ nbf: now - 7200, exp: now - 3600 }),
      wrongAudience: issuer.token({ aud: randomUUID() }),
      wrongIssuer: issuer.token({ iss: 'https://issuer.example/v2.0' }),
      wrongScope: issuer.token({ scp: 'other' }),
      tampered: issuer.token().replace(/.{8}$/, 'AAAAAAAA'),
    };
    const start = async (name: string, url: string) =>
      undo.push(
        await startLocalApi({
          dll,
          url,
          name,
          results: RESULTS,
          readyPath: '/health/ready',
          signedIn: { path: '/api/v1/kundali/capabilities', token: issuer.token() },
          environment: {
            ...issuer.environment,
            ...Object.fromEntries(
              ['Global', 'AuthenticatedStandard', 'ExpensiveAstrology', 'Authentication', 'PublicRead'].map(
                (policy) => [`ApiProtection__RateLimiting__${policy}__PermitLimit`, '100000'],
              ),
            ),
            // The suite's workers share one user.
            HeavyRequests__ConcurrentPerUser: '1000',
            Database__ConnectionString: postgres.createDatabase(name, 'prepared'),
            Database__ApplyMigrationsOnStartup: 'false',
            // Empty is off, so that settings of your shell never reach a rule engine or real storage.
            RuleEngine__BaseUrl: '',
            Storage__BlobEndpoint: '',
            // The defaults are the production gateway and mailbox.
            MyVedicDayApi__BaseUrl: `${HELPER_URL}/`,
            EmailSettings__Enabled: 'false',
            EmailSettings__SmtpHost: '127.0.0.1',
            Integrations__MicrosoftGraph__Enabled: 'false',
            TransportSecurity__RedirectHttpToHttps: 'false',
          },
        }),
      );
    await start('api', target.baseUrl);
    await start('quiet', quiet.baseUrl);
    process.env.QA_LOCAL_TOKENS = JSON.stringify(tokens);
    return cleanUp;
  } catch (error) {
    await cleanUp().catch(console.error);
    throw error;
  }
}
