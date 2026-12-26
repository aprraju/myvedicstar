import { routes } from '../endpoints.manifest.ts';
import { expect, helper, target, test, User } from '../support/fixtures.ts';
import { quiet } from '../support/target.ts';
import { samples } from '../support/samples.ts';

/** The rows of every table except the cache, which any read may fill. */
const rows = async () =>
  (await helper<string[]>('/qa/tables')).filter((line) => !line.startsWith('myvedicstar.cache_entries|'));
const changed = (before: string[], after: string[]) =>
  after.filter((line) => !before.includes(line)).map((line) => line.split('|')[0]!);

// One after the other: each needs the quiet database for itself.
test.describe.configure({ mode: 'default' });

/** Only routes that save nothing may run on live, so this is what allows them to. */
test('a route saves data only if the manifest says so', async () => {
  test.skip(target.name === 'live', 'looks into the database of a local API');
  test.setTimeout(120_000);
  const gets = routes.filter(({ method }) => method === 'GET');
  const user = await User.create(quiet);
  const saved: Record<string, string[]> = {};
  for (const { path } of gets) {
    const sample = await samples[`GET ${path}`]!(user);
    const before = await rows();
    for (let time = 0; time < 2; time++) {
      const response = await user.api.get(sample.path, sample.query ? { query: sample.query } : {});
      expect(response.status, path).toBe(sample.status ?? 200);
    }
    const tables = changed(before, await rows());
    if (tables.length > 0) saved[path] = tables;
  }
  expect(saved).toEqual({
    '/api/v1/kundali/comparisons/{profileA}/{profileB}': [
      'myvedicstarkundali."KundaliAshtakootaComparisons"',
    ],
    '/api/v1/kundali/{profileId}/sections': ['myvedicstarkundali."KundaliVarshaphal"'],
    '/api/v1/kundali/{profileId}/sections/varshaphal': ['myvedicstarkundali."KundaliVarshaphal"'],
  });
  expect(Object.keys(saved)).toEqual(
    gets.filter(({ effect }) => effect === 'read-stores').map(({ path }) => path),
  );
});

/** Users for whom a route could take another way through the code, and what a sample's profile is for them. */
const situations: Readonly<Record<string, (user: User) => Partial<Pick<User, 'kundali'>>>> = {
  'an ordinary profile': () => ({}),
  'a profile without a generated Kundali': (user) => ({ kundali: () => user.profile() }),
  'an unknown birth time': (user) => ({ kundali: () => user.kundali({ birthTime: null }) }),
  'a user who never signed in to the API': () => ({}),
};
for (const [name, change] of Object.entries(situations))
  test(`reads save nothing, also not after the answer: ${name}`, async () => {
    test.skip(target.name === 'live', 'looks into the database of a local API');
    test.setTimeout(60_000);
    const owner = await User.create(quiet);
    const user = Object.assign(Object.create(owner) as User, change(owner));
    const reader = name.startsWith('a user who never') ? await User.unregistered(quiet) : owner;
    const reads = routes.filter(({ method, effect }) => method === 'GET' && effect !== 'read-stores');
    const requests = [];
    for (const { path } of reads) requests.push(await samples[`GET ${path}`]!(user));
    const before = await rows();
    for (const { path, query } of requests)
      expect((await reader.api.get(path, query ? { query } : {})).status, path).toBeLessThan(500);
    await new Promise((resolve) => setTimeout(resolve, 1500));
    expect(changed(before, await rows())).toEqual([]);
  });
