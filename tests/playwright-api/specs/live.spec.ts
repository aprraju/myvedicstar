import type { Profile } from '../support/answers.ts';
import { routes } from '../endpoints.manifest.ts';
import { expect, ok, target, test } from '../support/fixtures.ts';

/** On live the tests save nothing, so they read what the synthetic test user already has. */
const RULING = { latitude: 17.39, longitude: 78.49, tz: 'Asia/Kolkata' };

const reads = routes.filter(({ method, effect }) => method === 'GET' && effect === 'read');
for (const { path } of target.name === 'live' ? reads : [])
  test(`live: ${path} answers the test user @smoke`, async ({ live }) => {
    let url = path;
    if (path.includes('{')) {
      const [first] = await ok<Profile[]>(live.get('/api/v1/vedic-profiles'));
      test.skip(!first, 'the test user has no Vedic profile');
      url = path.replace(/\{(profileId|id)\}/, first!.id);
    }
    const response = await live.get(url, path.endsWith('ruling-planets') ? { query: RULING } : {});
    expect(response.status, `${path}: correlation ID ${response.correlationId}`).toBe(200);
    expect(response.headers.get('content-type')).toContain('application/json');
  });
