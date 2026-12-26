import type { Problem, Profile, View } from '../support/answers.ts';
import { answer, birth, expect, helper, ok, test } from '../support/fixtures.ts';
import { report } from '../support/samples.ts';

const PROFILES = '/api/v1/vedic-profiles';

test('what you save is what you read back', async ({ user }) => {
  const body = birth({ name: 'అనూష', timeAccuracyNote: 'From the hospital', occupation: 'Teacher' });
  const created = await answer<Profile>(201, user.api.request('POST', PROFILES, { body }));
  expect(created).toMatchObject({ ...body, revision: 1 });
  expect(await ok(user.api.get(`${PROFILES}/${created.id}`))).toEqual(created);
});

test('a profile can be saved, changed and used without an occupation', async ({ user }) => {
  const created = await user.profile({ occupation: null });
  expect(created.occupation).toBeNull();
  const change = (occupation: string | null, revision: number) =>
    ok<Profile>(
      user.api.request('PUT', `${PROFILES}/${created.id}`, { body: { ...birth({ occupation }), revision } }),
    );
  expect(await change('Teacher', 1)).toMatchObject({ occupation: 'Teacher' });
  expect(await change(null, 2)).toMatchObject({ occupation: null });
  await answer(202, user.api.request('POST', `/api/v1/kundali/${created.id}/generations`));
});

test('a change makes the Kundali out of date until it is generated again', async ({ user }) => {
  const { id } = await user.kundali();
  const view = () => ok<View>(user.api.get(`/api/v1/kundali/${id}`));
  expect((await view()).currentRevision).toMatchObject({ revision: 1, isStale: false });
  const body = { ...birth({ dateOfBirth: '1991-02-03' }), revision: 1 };
  expect(await ok<Profile>(user.api.request('PUT', `${PROFILES}/${id}`, { body }))).toMatchObject({
    dateOfBirth: '1991-02-03',
    revision: 2,
  });
  expect((await view()).currentRevision).toMatchObject({ revision: 1, isStale: true });
  await answer(202, user.api.request('POST', `/api/v1/kundali/${id}/generations`));
  expect((await view()).currentRevision).toMatchObject({ revision: 2, isStale: false });
});

test('a change based on an old copy is refused and saves nothing', async ({ user }) => {
  const { id } = await user.profile();
  const body = { ...birth({ name: 'Other' }), revision: 9 };
  await answer<Problem>(409, user.api.request('PUT', `${PROFILES}/${id}`, { body }));
  expect(await ok<Profile>(user.api.get(`${PROFILES}/${id}`))).toMatchObject({
    name: 'QA Person',
    revision: 1,
  });
});

test('an account has one profile of its owner', async ({ user }) => {
  const self = { relationship: 'Self', customRelationship: null };
  await user.profile(self);
  const { detail } = await answer<Problem>(409, user.api.request('POST', PROFILES, { body: birth(self) }));
  expect(detail).toContain('only one Self');
});

test('a deleted profile is gone, with everything calculated from it', async ({ user }) => {
  const profile = await user.kundali();
  const { id } = profile;
  const kundali = `/api/v1/kundali/${id}`;
  const other = await user.profile({ dateOfBirth: '1988-03-04' });
  await report(user, profile);
  const alerts = { eventTypes: ['saturn-ingress'], channel: 'email' };
  await ok(user.api.request('PUT', `${kundali}/alerts`, { body: alerts }));
  await ok(user.api.request('PUT', `${kundali}/preferences`, { body: { chartStyle: 'East', revision: 0 } }));
  await ok(user.api.get(`${kundali}/sections/varshaphal`));
  await ok(user.api.get(`/api/v1/kundali/comparisons/${id}/${other.id}`));
  // The invalidation log keeps IDs and revisions only, by design.
  const left = async () =>
    (await helper<string[]>(`/qa/mentions?id=${id}`)).filter((table) => !table.includes('Invalidations'));
  expect(await left()).toEqual([
    'myvedicstarkundali."KundaliAggregates"',
    'myvedicstarkundali."KundaliAlertPreferences"',
    'myvedicstarkundali."KundaliAshtakootaComparisons"',
    'myvedicstarkundali."KundaliInputSnapshots"',
    'myvedicstarkundali."KundaliPreferences"',
    'myvedicstarkundali."KundaliReports"',
    'myvedicstarkundali."KundaliResultRevisions"',
    'myvedicstarkundali."KundaliVarshaphal"',
    'myvedicstarvedicprofiles."VedicProfiles"',
  ]);

  const response = await user.api.request('DELETE', `${PROFILES}/${id}`);
  expect(response.status).toBe(204);
  await answer(404, user.api.get(`${PROFILES}/${id}`));
  await answer(404, user.api.get(kundali));
  expect(await ok<Profile[]>(user.api.get(PROFILES))).toMatchObject([{ id: other.id }]);
  expect(await left()).toEqual([]);
});

const window = (from: string, to: string) => ({
  birthTimeMode: 'Approximate',
  birthTime: null,
  birthTimeFrom: from,
  birthTimeTo: to,
});
const DETAILS = 'details are invalid';
const TIMES = 'second-precision local times';
const PLACE = 'valid coordinates and an IANA timezone';
const wrong: readonly [string, Record<string, unknown>, string][] = [
  ['no name', { name: '' }, DETAILS],
  ['a very long name', { name: 'x'.repeat(500) }, DETAILS],
  ['no place name', { locationName: '' }, DETAILS],
  ['no gender', { gender: '' }, DETAILS],
  ['a birth in the future', { dateOfBirth: '2100-01-01' }, 'in the future'],
  ['a latitude past the pole', { latitude: 91 }, PLACE],
  ['a longitude past the date line', { longitude: 181 }, PLACE],
  ['an unknown time zone', { timezoneId: 'Mars/Base' }, PLACE],
  ['a known time that is missing', { birthTimeMode: 'Known', birthTime: null }, TIMES],
  ['an unknown time mode', { birthTimeMode: 'Guess' }, TIMES],
  ['a time window across midnight', window('23:00:00', '01:00:00'), 'must not cross midnight'],
  ['an unknown relationship', { relationship: 'Boss' }, 'supported relationship'],
  ['no text for another relationship', { customRelationship: null }, 'supported relationship'],
];
for (const [name, changes, message] of wrong)
  test(`${name} is refused and saves nothing`, async ({ user }) => {
    const call = user.api.request('POST', PROFILES, { body: birth(changes) });
    expect((await answer<Problem>(400, call)).detail).toContain(message);
    expect(await ok(user.api.get(PROFILES))).toEqual([]);
  });

test('a date that is not a date names the field', async ({ user }) => {
  const body = birth({ dateOfBirth: 'yesterday' });
  const { errors } = await answer<Problem>(400, user.api.request('POST', PROFILES, { body }));
  expect(Object.keys(errors ?? {})).toContain('$.dateOfBirth');
});
