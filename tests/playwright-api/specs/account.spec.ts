import type { Problem, Settings } from '../support/answers.ts';
import { DAY_FAILS_AT } from '../support/helper-server.ts';
import { answer, expect, ok, test } from '../support/fixtures.ts';
import { addLocation, place } from '../support/samples.ts';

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
