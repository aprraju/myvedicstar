import { readdirSync, readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

import {
  compareWithReference,
  describe,
  readPath,
  type Comparison,
  type Expectation,
  type KnownDifference,
  type ReferenceCase,
} from '@aprraju/api-test-kit';

import type { Comparison as Pair } from '../support/answers.ts';
import { expect, ok, test, type User } from '../support/fixtures.ts';
import { vargaSign } from '../support/vargas.ts';

interface Birth {
  birthDate: string;
  birthTime: string | null;
  birthTimeMode: string;
  latitude: number;
  longitude: number;
  timeZone: string;
  ayanamsa: string;
}
/** The reasons that the API gives for a value it does not offer without an exact birth time. */
const WITHHELD = ['requires-exact-birth-time', 'unvalidated-reference'];
type Reader = (expectation: Expectation) => unknown;

const file = (path: string) =>
  fileURLToPath(new URL(`../test-data/expected-results/${path}`, import.meta.url));
const json = <T>(path: string) => JSON.parse(readFileSync(path, 'utf8')) as T;
const known = json<KnownDifference[]>(file('known-differences.json'));
const cases = (module: string) =>
  readdirSync(file(`reference/${module}`))
    .filter((name) => name.endsWith('.json'))
    .sort()
    .map((name) => json<ReferenceCase>(file(`reference/${module}/${name}`)));

/** The longitude that a divisional sign of a case comes from, and how far off it may be. */
function source(reference: ReferenceCase, key: string) {
  const [, body, division] = /^(\w+)\.D(\d+)$/.exec(key) ?? [];
  const longitude = reference.expected.find((item) => item.key === `${body}.longitude`);
  if (!division || typeof longitude?.value !== 'number') return undefined;
  return { division: Number(division), longitude: longitude.value, tolerance: longitude.tolerance!.value };
}

/** Whether a divisional sign is the one just across the boundary, within the tolerance of the case itself. */
function isJustAcross(reference: ReferenceCase, { key, actual }: Comparison): boolean {
  const from = reference.expected.find((item) => item.key === key)?.nearBoundary && source(reference, key);
  if (!from) return false;
  const { division, longitude, tolerance } = from;
  return [longitude - tolerance, longitude + tolerance].some((at) => vargaSign(division, at) === actual);
}

function report(module: string, reference: ReferenceCase, read: Reader, open: readonly string[] = []) {
  const expected = reference.expected.filter(({ key }) => !open.includes(key));
  const results = compareWithReference({ ...reference, expected }, module, read, known).map((item) =>
    item.outcome === 'different' && isJustAcross(reference, item)
      ? { ...item, outcome: 'near-boundary' as const }
      : item,
  );
  const count = (outcome: Comparison['outcome']) => results.filter((item) => item.outcome === outcome).length;
  const annotate = (type: string, description: string) => test.info().annotations.push({ type, description });
  // Read by support/reference-reporter.ts.
  annotate(
    'reference',
    JSON.stringify({
      module,
      status: reference.status,
      compared: results.length,
      match: count('match'),
      nearBoundary: count('near-boundary'),
      open: open.length,
    }),
  );
  for (const item of results.filter(({ knownDifference }) => knownDifference))
    annotate(`known-difference ${item.knownDifference}`, describe([item])[0]!);
  for (const line of describe(results.filter((item) => item.outcome === 'near-boundary')))
    annotate('near-boundary', line);
  expect(describe(results.filter((item) => item.outcome === 'different')), reference.caseId).toEqual([]);
}

/** A profile for the birth, in an account that uses the case's ayanamsa. */
async function born(user: User, birth: Birth) {
  const time = birth.birthTime && (birth.birthTime.length === 5 ? `${birth.birthTime}:00` : birth.birthTime);
  const window = birth.birthTimeMode === 'Approximate' && {
    birthTimeFrom: '06:00:00',
    birthTimeTo: '07:00:00',
  };
  return user.profile({
    dateOfBirth: birth.birthDate,
    birthTime: time,
    birthTimeMode: birth.birthTimeMode,
    latitude: birth.latitude,
    longitude: birth.longitude,
    timezoneId: birth.timeZone,
    ...window,
  });
}

const births = cases('kundali') as (ReferenceCase & { input: Birth })[];

test('the copy of the chart rules gives every sign that the cases expect', () => {
  const signs = births.flatMap((reference) =>
    reference.expected.flatMap(({ key, value }) => {
      const from = source(reference, key);
      return from ? [[reference.caseId, key, value, vargaSign(from.division, from.longitude)] as const] : [];
    }),
  );
  expect(signs.length).toBeGreaterThan(4000);
  expect(signs.filter(([, , expected, actual]) => expected !== actual)).toEqual([]);
});

test.describe('kundali', () => {
  for (const reference of births)
    test(`${reference.caseId} (${reference.status})`, async ({ user }) => {
      const { ayanamsa } = reference.input;
      const body = { defaultTradition: null, defaultLocationId: null, revision: 0, ayanamsa };
      await ok(user.api.request('PUT', '/api/v1/settings', { body }));
      const { id } = await born(user, reference.input);
      const section = (name: string, query = {}) =>
        ok<Record<string, unknown>>(user.api.get(`/api/v1/kundali/${id}/sections/${name}`, { query }));

      const [planets, vargas, dashas, yogini, yogas] = await Promise.all([
        section('planets'),
        section('vargas'),
        section('dashas', { system: 'vimshottari' }),
        section('dashas', { system: 'yogini' }),
        section('yogas'),
      ]);
      if (reference.input.birthTime === null) {
        report('kundali', reference, ({ key }) => {
          // Withheld means no value and a reason, so that an empty answer is never taken for it.
          const judge = (values: unknown[], reasons: unknown[]) => {
            if (values.some((value) => value !== null)) return 'published';
            return reasons.some((reason) => WITHHELD.includes(String(reason))) ? 'withheld' : 'missing';
          };
          const why = (path: string) => `$.unsupported[?(@.path=='${path}')].reason`;
          if (key === 'vimshottari')
            return judge(readPath(dashas, '$.mahadashas[*]'), readPath(dashas, why('VimshottariMahadashas')));
          const body = key.split('.')[0]!.toLowerCase();
          if (body === 'ascendant')
            return judge(readPath(planets, '$.ascendant.longitude'), readPath(dashas, why('Ascendant')));
          const planet = `$.planets[?(@.planet=='${body}')]`;
          return judge(
            readPath(planets, `${planet}.longitude`),
            readPath(planets, `${planet}.unsupported[*].reason`),
          );
        });
        return;
      }
      const parts = await Promise.all(
        [0, 1].map((path) => section('dashas/periods', { system: 'vimshottari', path: String(path) })),
      );
      // The API may withhold a value only if it says why: far north it gives no ascendant and so no houses.
      const reasons = readPath(planets, '$.planets[*].unsupported[*].reason');
      const noAscendant = reasons.includes('unvalidated-reference');
      const provisional = readPath(vargas, "$.vargas[?(@.divisional=='D60')].precision.reason")[0];
      const lagna = readPath(vargas, "$.vargas[?(@.divisional=='D60')].ascendantSign")[0];
      const open = provisional === 'provisional-divisional' && lagna === undefined && !noAscendant;
      const read: Reader = ({ key, path }) => {
        const part = /^vimshottari\[(\d)\]\.antardasha\[(\d+)\]\.(lord|end)$/.exec(key);
        const name = (field: string) => (field === 'end' ? 'endUtc' : field);
        if (part) return readPath(parts[Number(part[1])], `$.periods[${part[2]}].${name(part[3]!)}`)[0];
        const period = /^yogini\[(\d+)\]\.(lord|end)$/.exec(key);
        if (period) return readPath(yogini, `$.mahadashas[${period[1]}].${name(period[2]!)}`)[0];
        if (!path) throw new Error(`No reader for ${key}.`);
        const answer = /\.D\d+$/.test(key)
          ? vargas
          : key.startsWith('vimshottari')
            ? dashas
            : key.startsWith('yoga.')
              ? yogas
              : planets;
        const value = readPath(answer, path)[0];
        return value === undefined && noAscendant && /^Ascendant\.|\.house$/.test(key) ? null : value;
      };
      report('kundali', reference, read, open ? ['Ascendant.D60'] : []);
    });
});

test.describe('compatibility', () => {
  /** "mumbai 1975-11-03T04:12" is the birth of a Kundali case. */
  const find = (text: string) => {
    const [city, time] = text.split(' ');
    const name = `KUNDALI-${city}-${time!.slice(0, 10)}-LAHIRI`.toUpperCase();
    const found = births.find(({ caseId }) => caseId === name);
    if (!found) throw new Error(`No Kundali case for ${text}.`);
    return found.input;
  };

  for (const reference of cases('compatibility'))
    test(`${reference.caseId} (${reference.status})`, async ({ user }) => {
      test.skip(reference.calculation === 'muhurta.taraBala', 'no route of MyVedicStar gives this table');
      const { bride, groom } = reference.input as Record<'bride' | 'groom', { birth: string }>;
      const [a, b] = [await born(user, find(bride.birth)), await born(user, find(groom.birth))];
      const pair = await ok<Pair>(
        user.api.get(`/api/v1/kundali/comparisons/${a.id}/${b.id}`, { query: { bride: a.id } }),
      );
      report('compatibility', reference, ({ path }) => readPath(pair, path!)[0]);
    });
});
