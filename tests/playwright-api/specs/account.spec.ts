import type { Problem, Settings } from '../support/answers.ts';
import { DAY_FAILS_AT } from '../support/helper-server.ts';
import { answer, expect, helper, ok, test, User } from '../support/fixtures.ts';
import { addLocation, place, report } from '../support/samples.ts';

interface Account {
  displayName: string;
  city: string | null;
  phoneNumber: string | null;
  revision: number;
}

test.describe('account', () => {
  const PROFILE = '/api/v1/auth/profile';

  test('signing in again keeps the changes you made', async ({ user }) => {
    const changes = { city: 'Austin', phoneNumber: '+1 512 555 0100' };
    await ok(user.api.request('PATCH', PROFILE, { body: { revision: 0, changes } }));
    await ok(user.api.request('POST', '/api/v1/auth/login'));
    expect(await ok<Account>(user.api.get(PROFILE))).toMatchObject({ ...changes, revision: 1 });
  });

  test('a change based on an old copy is refused and saves nothing', async ({ user }) => {
    await ok(user.api.request('PATCH', PROFILE, { body: { revision: 0, changes: { city: 'Austin' } } }));
    const body = { revision: 0, changes: { city: 'Dallas' } };
    const { detail } = await answer<Problem>(400, user.api.request('PATCH', PROFILE, { body }));
    expect(detail).toContain('changed in another session');
    expect(await ok<Account>(user.api.get(PROFILE))).toMatchObject({ city: 'Austin', revision: 1 });
  });

  const wrong: readonly [string, Record<string, string>, string][] = [
    ['an unknown field', { role: 'admin' }, 'Unknown profile field'],
    ['an email address without a domain', { email: 'nobody' }, 'valid email address'],
    ['a phone number that is too short', { phoneNumber: '12' }, 'phone number'],
    ['no display name', { displayName: ' ' }, 'display name'],
    ['a postal code that is too long', { postalCode: '1'.repeat(21) }, 'postalCode'],
  ];
  for (const [name, changes, message] of wrong)
    test(`${name} is refused`, async ({ user }) => {
      const call = user.api.request('PATCH', PROFILE, { body: { revision: 0, changes } });
      expect((await answer<Problem>(400, call)).detail).toContain(message);
    });
});

test.describe('settings', () => {
  const SETTINGS = '/api/v1/settings';
  const empty = { defaultTradition: null, defaultLocationId: null, revision: 0 };

  test('choices are saved, and a save without them keeps them', async ({ user }) => {
    const choices = { chartStyle: 'east-indian', ayanamsa: 'raman', dashaSystem: 'yogini' };
    const { locationId } = await addLocation(user);
    const chosen = { defaultTradition: 'telugu', defaultLocationId: locationId, ...choices };
    await ok(user.api.request('PUT', SETTINGS, { body: { ...chosen, revision: 0 } }));
    expect(await ok<Settings>(user.api.get(SETTINGS))).toMatchObject({ ...chosen, revision: 1 });

    await ok(user.api.request('PUT', SETTINGS, { body: { ...empty, revision: 1 } }));
    expect(await ok<Settings>(user.api.get(SETTINGS))).toMatchObject({
      ...empty,
      ...choices,
      revision: 2,
    });
  });

  const wrong: readonly [string, Record<string, unknown>, string][] = [
    ['an old copy', { revision: 5 }, 'changed in another session'],
    ['a tradition that MyVedicDay does not have', { defaultTradition: 'klingon' }, 'supported tradition'],
    ['an unknown ayanamsa', { ayanamsa: 'x' }, 'supported ayanamsa'],
    ['an unknown chart style', { chartStyle: 'x' }, 'supported chart style'],
  ];
  for (const [name, changes, message] of wrong)
    test(`${name} is refused and saves nothing`, async ({ user }) => {
      const call = user.api.request('PUT', SETTINGS, { body: { ...empty, ...changes } });
      expect((await answer<Problem>(400, call)).detail).toContain(message);
      expect(await ok<Settings>(user.api.get(SETTINGS))).toMatchObject({ revision: 0 });
    });

  test('saving the same place twice keeps one, and deleting it clears the default', async ({ user }) => {
    const { locationId } = await addLocation(user);
    expect((await addLocation(user)).locationId).toBe(locationId);
    await ok(user.api.request('PUT', SETTINGS, { body: { ...empty, defaultLocationId: locationId } }));
    await ok(user.api.request('DELETE', `${SETTINGS}/locations/${locationId}`));
    expect(await ok(user.api.get(`${SETTINGS}/locations`))).toEqual([]);
    expect(await ok<Settings>(user.api.get(SETTINGS))).toMatchObject({ defaultLocationId: null });
  });

  const places: readonly [string, Record<string, unknown>, number, string][] = [
    ['a time zone of another country', { timeZone: 'America/Chicago' }, 400, 'does not match'],
    ['a latitude past the pole', { latitude: 99 }, 400, 'valid location'],
    ['MyVedicDay out of order', { latitude: DAY_FAILS_AT }, 503, ''],
  ];
  for (const [name, changes, status, message] of places)
    test(`place: ${name} answers ${status}`, async ({ user }) => {
      const call = user.api.request('POST', `${SETTINGS}/locations`, { body: place(changes) });
      const problem = await answer<Problem>(status, call);
      expect(problem.detail ?? '').toContain(message);
      expect(problem.title).not.toContain('Exception');
      expect(await ok(user.api.get(`${SETTINGS}/locations`))).toEqual([]);
    });
});

test.describe("a user's own data", () => {
  const ACCOUNT = '/api/v1/auth/account';
  const alerts = { eventTypes: ['saturn-ingress'], channel: 'email' };

  /** An account with a row in every table that the API writes for a user. */
  const fill = async (user: User) => {
    const profile = await user.kundali({ name: 'Mine' });
    const other = await user.profile({ dateOfBirth: '1988-03-04' });
    const { locationId } = await addLocation(user);
    const settings = { defaultTradition: 'telugu', defaultLocationId: locationId, revision: 0 };
    await ok(user.api.request('PUT', '/api/v1/settings', { body: settings }));
    const kundali = `/api/v1/kundali/${profile.id}`;
    await ok(user.api.request('PUT', `${kundali}/alerts`, { body: alerts }));
    await ok(
      user.api.request('PUT', `${kundali}/preferences`, { body: { chartStyle: 'East', revision: 0 } }),
    );
    await ok(user.api.get(`${kundali}/sections/varshaphal`));
    await ok(user.api.get(`/api/v1/kundali/comparisons/${profile.id}/${other.id}`));
    await report(user, profile);
    // An edit, so that the log of profile changes has a row too.
    const { birthTimeMode, birthTime, birthTimeFrom, birthTimeTo, ...same } = profile as never as Record<
      string,
      unknown
    >;
    const body = { ...same, birthTimeMode, birthTime, birthTimeFrom, birthTimeTo, name: 'Mine, edited' };
    await ok(user.api.request('PUT', `/api/v1/vedic-profiles/${profile.id}`, { body }));
    const { id } = await ok<{ id: string }>(user.api.get('/api/v1/auth/profile'));
    return { id, profile };
  };

  test('the export has everything the user entered, and nothing of anyone else', async ({ user }) => {
    const { id, profile } = await fill(user);
    const stranger = await fill(await User.create());
    const response = await user.api.get(`${ACCOUNT}/export`);
    expect(response.status, response.text.slice(0, 300)).toBe(200);
    expect(response.headers.get('cache-control')).toContain('no-store');
    expect(response.headers.get('content-disposition')).toContain('myvedicstar-data.json');
    expect(response.json()).toMatchObject({
      account: { id },
      signIns: [{ signedIn: true }],
      settings: { defaultTradition: 'telugu', locations: [{ city: 'Hyderabad' }] },
      vedicProfiles: expect.arrayContaining([
        expect.objectContaining({
          id: profile.id,
          details: expect.objectContaining({ name: 'Mine, edited', dateOfBirth: '1990-01-15' }),
        }),
      ]),
      kundali: expect.arrayContaining([
        {
          profileId: profile.id,
          preferences: expect.objectContaining({ chartStyle: 'East' }),
          alerts: [expect.objectContaining({ eventType: 'saturn-ingress' })],
        },
        // Never saved, so there is nothing to export.
        { profileId: expect.not.stringContaining(profile.id), preferences: null, alerts: [] },
      ]),
    });
    expect(response.text).not.toContain(stranger.id);
    expect(response.text).not.toContain(stranger.profile.id);
  });

  test('a deleted account leaves nothing behind, and other accounts are untouched', async ({ user }) => {
    const { id, profile } = await fill(user);
    const stranger = await User.create();
    const kept = await fill(stranger);
    const mentions = (of: string) => helper<string[]>(`/qa/mentions?id=${of}`);
    const before = await mentions(kept.id);
    // Every kind of row is there first, so an empty answer afterwards means something.
    expect(await mentions(id)).toEqual(before);
    expect(before.length).toBeGreaterThanOrEqual(12);

    await answer(204, user.api.request('DELETE', ACCOUNT));

    expect([await mentions(id), await mentions(profile.id)]).toEqual([[], []]);
    expect(await mentions(kept.id)).toEqual(before);
    await answer(404, user.api.get('/api/v1/auth/profile'));
    await answer(404, user.api.request('DELETE', ACCOUNT));

    // Signing in again starts a new account.
    await ok(user.api.request('POST', '/api/v1/auth/login'));
    expect((await ok<{ id: string }>(user.api.get('/api/v1/auth/profile'))).id).not.toBe(id);
    expect(await ok(user.api.get('/api/v1/vedic-profiles'))).toEqual([]);
  });
});
