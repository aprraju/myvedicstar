import { routes } from '../endpoints.manifest.ts';
import { expect, helper, target, test, User } from '../support/fixtures.ts';
import { quiet } from '../support/target.ts';
import { samples } from '../support/samples.ts';

/** The rows of every table except the cache, which any read may fill. */
const rows = async () =>
  (await helper<string[]>('/qa/tables')).filter((line) => !line.startsWith('myvedicstar.cache_entries|'));
const changed = (before: string[], after: string[]) =>
  after.filter((line) => !before.includes(line)).map((line) => line.split('|')[0]!);

/** Only routes that save nothing may run on live, so this is what allows them to. One test: it needs a quiet database. */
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
    '/api/v1/kundali/{profileId}/sections/varshaphal': ['myvedicstarkundali."KundaliVarshaphal"'],
  });
  expect(Object.keys(saved)).toEqual(
    gets.filter(({ effect }) => effect === 'read-stores').map(({ path }) => path),
  );
});
