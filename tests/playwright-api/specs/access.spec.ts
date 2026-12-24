import { routes } from '../endpoints.manifest.ts';
import type { Location, Profile } from '../support/answers.ts';
import { badToken, birth, expect, ok, target, test, User, type BadToken } from '../support/fixtures.ts';
import { expectBug } from '../support/known-bugs.ts';
import { addLocation, place, report } from '../support/samples.ts';

const NOBODY = '00000000-0000-4000-8000-000000000000';
const example = (path: string) => path.replace(/\{\w+\}/g, NOBODY);
const isEmail = (path: string) => path.endsWith('/email/send');
const isLiveRead = (effect: string) => effect === 'read' || effect === 'read-external';
const signedIn = routes.filter(({ path }) => !isEmail(path));

for (const { method, path, effect } of signedIn)
  test(`${method} ${path} refuses a request without sign-in @smoke`, async ({ anonymous }) => {
    test.skip(target.name === 'live' && !isLiveRead(effect), 'not a proven read, so it never runs on live');
    const response = await anonymous.request(method, example(path), { token: null });
    expect(response.status, response.text.slice(0, 200)).toBe(401);
  });

test.describe('bad tokens', () => {
  test.skip(target.name === 'live', 'Bad tokens are made by the local sign-in service');

  const refusals: readonly [BadToken, number][] = [
    ['expired', 401],
    ['wrongAudience', 401],
    ['wrongIssuer', 401],
    ['tampered', 401],
    ['wrongScope', 403],
  ];
  for (const [name, status] of refusals)
    test(`${name}: every route answers ${status}`, async ({ anonymous }) => {
      const answers = await Promise.all(
        signedIn.map(async ({ method, path }) => {
          const response = await anonymous.request(method, example(path), { token: badToken(name) });
          return [method, path, response.status];
        }),
      );
      expect(answers).toEqual(signedIn.map(({ method, path }) => [method, path, status]));
    });
});

test.describe('platform', () => {
  test.skip(target.name === 'live', 'Health checks have no public address');

  for (const path of ['/health/live', '/health/ready'])
    test(`${path} answers without sign-in`, async ({ anonymous }) => {
      const response = await anonymous.get(path, { token: null });
      expect([response.status, response.text]).toEqual([200, 'Healthy']);
    });
});

test.describe("another user's data", () => {
  const bodies: Readonly<Record<string, unknown>> = {
    'PUT /api/v1/kundali/{profileId}/alerts': { eventTypes: ['saturn-ingress'], channel: 'email' },
    'PUT /api/v1/kundali/{profileId}/preferences': { chartStyle: 'East', revision: 0 },
    'POST /api/v1/kundali/{profileId}/reports': { variant: 'short', sections: ['overview'], locale: null },
    'PUT /api/v1/vedic-profiles/{id}': { ...birth({ name: 'Taken over' }), revision: 1 },
  };
  // These two succeed for anything that is not yours, and change nothing.
  const silent: Readonly<Record<string, number>> = {
    'DELETE /api/v1/kundali/{profileId}/alerts': 204,
    'DELETE /api/v1/settings/locations/{locationId}': 200,
  };
  const alerts = { eventTypes: ['jupiter-ingress'], channel: 'email' };
  const owned = routes.filter(({ path }) => path.includes('{'));

  for (const { method, path } of owned)
    test(`${method} ${path} does not find it`, async ({ user }) => {
      const stranger = await User.create();
      const profile = await user.kundali();
      await ok(user.api.request('PUT', `/api/v1/kundali/${profile.id}/alerts`, { body: alerts }));
      const location = await addLocation(user);
      const { reportId } = path.includes('{reportId}') ? await report(user, profile) : { reportId: '' };
      const url = path
        .replace(/\{(profileId|profileA|id)\}/, profile.id)
        .replace('{profileB}', (await stranger.profile()).id)
        .replace('{reportId}', reportId)
        .replace('{locationId}', location.locationId);
      const response = await stranger.api.request(method, url, { body: bodies[`${method} ${path}`] });

      // The owner's data is untouched, whatever the answer was.
      expect(await ok<Profile>(user.api.get(`/api/v1/vedic-profiles/${profile.id}`))).toMatchObject({
        name: profile.name,
        revision: profile.revision,
      });
      expect(await ok(user.api.get(`/api/v1/kundali/${profile.id}/alerts`))).toEqual({
        subscriptions: [alerts],
      });
      expect(await ok(user.api.get(`/api/v1/kundali/${profile.id}/preferences`))).toMatchObject({
        revision: 0,
      });
      expect(await ok(user.api.get('/api/v1/settings/locations'))).toHaveLength(1);

      if (method === 'DELETE' && path === '/api/v1/vedic-profiles/{id}') expectBug('S2', response);
      expect(response.status, response.text.slice(0, 300)).toBe(silent[`${method} ${path}`] ?? 404);
    });

  test("your own profile does not open another user's report", async ({ user }) => {
    const profile = await user.kundali();
    const { reportId } = await report(user, profile);
    const stranger = await User.create();
    const { id } = await stranger.kundali();
    const read = (who: User, of: string) => who.api.get(`/api/v1/kundali/${of}/reports/${reportId}`);
    expect((await read(user, profile.id)).status).toBe(200);
    expect((await read(stranger, id)).status).toBe(404);
  });

  test('lists show only your own', async ({ user }) => {
    const stranger = await User.create();
    const [mine, theirs] = [await user.profile(), await stranger.profile()];
    await addLocation(user);
    await stranger.api.request('POST', '/api/v1/settings/locations', { body: place({ city: 'Theirs' }) });
    const ids = async (who: User) =>
      (await ok<Profile[]>(who.api.get('/api/v1/vedic-profiles'))).map(({ id }) => id);
    expect([await ids(user), await ids(stranger)]).toEqual([[mine.id], [theirs.id]]);
    const cities = (await ok<Location[]>(user.api.get('/api/v1/settings/locations'))).map(({ city }) => city);
    expect(cities).toEqual(['Hyderabad']);
  });

  test("a stranger's place cannot become your default", async ({ user }) => {
    const { locationId } = await addLocation(await User.create());
    const body = { defaultTradition: null, defaultLocationId: locationId, revision: 0 };
    const response = await user.api.request('PUT', '/api/v1/settings', { body });
    expect(response.status, response.text).toBeGreaterThanOrEqual(400);
    expect(response.status).toBeLessThan(500);
    expect(await ok(user.api.get('/api/v1/settings'))).toMatchObject({
      defaultLocationId: null,
      revision: 0,
    });
  });
});
