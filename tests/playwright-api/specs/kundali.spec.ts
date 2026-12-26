import type { Comparison, Problem, View } from '../support/answers.ts';
import { answer, expect, ok, test, User } from '../support/fixtures.ts';
import { report } from '../support/samples.ts';

const KUNDALI = '/api/v1/kundali';
interface Period {
  lord: string;
  startUtc: string;
  endUtc: string;
}
interface Dashas {
  mahadashas: Period[];
}

test('generating twice starts one calculation', async ({ user }) => {
  const { id } = await user.kundali();
  const again = await answer<View>(202, user.api.request('POST', `${KUNDALI}/${id}/generations`));
  expect(again.currentRevision?.revision).toBe(1);
});

test('retrying while a generation is waiting is a conflict', async ({ user }) => {
  const { id } = await user.kundali();
  expect(await answer(409, user.api.request('POST', `${KUNDALI}/${id}/retry`))).toMatchObject({
    detail: 'Only a failed Kundali generation can be retried.',
  });
});

test('transits of now are reused for 30 minutes, also for another profile with the same Moon sign', async ({
  user,
}) => {
  type Transits = { computedAt: string; expiresAt: string };
  const read = async (query = {}) =>
    ok<Transits>(user.api.get(`${KUNDALI}/${(await user.profile()).id}/sections/transits`, { query }));
  const first = await read();
  expect(Date.parse(first.expiresAt) - Date.parse(first.computedAt)).toBe(30 * 60_000);
  expect(await read()).toEqual(first);
  expect((await read({ at: '2030-01-01T00:00:00Z' })).computedAt).not.toBe(first.computedAt);
});

test.describe('several sections in one request', () => {
  type Bundle = { sections: Record<string, unknown>; failed: string[] };
  const names = [
    ...[
      'overview',
      'planets',
      'charts',
      'charts:9',
      'vargas',
      'bhavas',
      'dashas:yogini',
      'ashtakavarga',
      'bala',
    ],
    ...['yogas', 'remedies', 'transits', 'varshaphal', 'basic-details', 'avakhada', 'friendship'],
    ...['karakas:bphs-8', 'avasthas', 'jaimini:bphs-8', 'upagrahas', 'kp'],
  ];
  const options: Record<string, string> = {
    charts: 'divisional',
    dashas: 'system',
    karakas: 'scheme',
    jaimini: 'scheme',
  };
  const bundle = (user: User, id: string, include: readonly string[]) =>
    user.api.get(`${KUNDALI}/${id}/sections`, { query: { include: include.join(',') } });

  test('gives exactly what the separate requests give', async ({ user }) => {
    const { id } = await user.kundali();
    const separate: Record<string, unknown> = {};
    for (const name of names) {
      const [section = '', option] = name.split(':');
      const path = section === 'overview' ? 'overview' : `sections/${section}`;
      const query = option ? { [options[section]!]: option } : {};
      separate[name] = await ok(user.api.get(`${KUNDALI}/${id}/${path}`, { query }));
    }
    // More names than one request may have, so two requests.
    const together: Record<string, unknown> = {};
    for (const part of [names.slice(0, 11), names.slice(11)]) {
      const { sections, failed } = await ok<Bundle>(bundle(user, id, part));
      expect(failed).toEqual([]);
      Object.assign(together, sections);
    }
    // The times of the calculation itself differ between any two requests.
    const steady = (value: unknown) =>
      JSON.parse(
        JSON.stringify(value, (key, inner: unknown) =>
          ['at', 'asOf', 'computedAt', 'generatedAt', 'calculatedAt'].includes(key) ? 'now' : inner,
        ),
      ) as unknown;
    expect(steady(together)).toEqual(steady(separate));
  });

  test('includes gochar, whose planets move between two requests', async ({ user }) => {
    type Gochar = { grahas: { graha: string }[] };
    const { id } = await user.profile();
    const { sections } = await ok<Bundle>(bundle(user, id, ['gochar', 'planets']));
    const alone = await ok<Gochar>(user.api.get(`${KUNDALI}/${id}/sections/gochar`));
    const together = sections.gochar as Gochar;
    expect(Object.keys(together)).toEqual(Object.keys(alone));
    expect(together.grahas.map(({ graha }) => graha)).toEqual(alone.grahas.map(({ graha }) => graha));
  });

  for (const [what, include] of [
    ['no name', []],
    ['an unknown name', ['planets', 'moods']],
    ['an option where there is none', ['planets:1']],
    ['a division that is not a number', ['charts:nine']],
    ['a system that does not exist', ['dashas:other']],
    ['more than 20 names', Array.from({ length: 21 }, (_, index) => `charts:${index + 1}`)],
  ] as const)
    test(`refuses ${what}`, async ({ user }) => {
      await answer(400, bundle(user, (await user.profile()).id, include));
    });
});

test.describe('periods', () => {
  for (const system of ['vimshottari', 'yogini', 'chara'])
    test(`${system}: periods follow each other, and their parts fill them`, async ({ user }) => {
      const { id } = await user.profile();
      const query = { system };
      const { mahadashas } = await ok<Dashas>(user.api.get(`${KUNDALI}/${id}/sections/dashas`, { query }));
      const joined = (periods: Period[]) =>
        periods.slice(1).every((period, index) => period.startUtc === periods[index]!.endUtc);
      expect(mahadashas.length).toBeGreaterThan(1);
      expect(joined(mahadashas)).toBe(true);
      expect(Date.parse(mahadashas[0]!.startUtc)).toBe(Date.parse('1990-01-15T01:00:00Z'));

      const { periods } = await ok<{ periods: Period[] }>(
        user.api.get(`${KUNDALI}/${id}/sections/dashas/periods`, { query: { system, path: '1' } }),
      );
      expect(joined(periods)).toBe(true);
      expect([periods[0]!.startUtc, periods.at(-1)!.endUtc]).toEqual([
        mahadashas[1]!.startUtc,
        mahadashas[1]!.endUtc,
      ]);
    });
});

test.describe('comparison', () => {
  test('gives the same result in either order, and needs the bride for two of the points', async ({
    user,
  }) => {
    const [a, b] = [await user.profile(), await user.profile({ dateOfBirth: '1988-03-04' })];
    const compare = (x: string, y: string, bride?: string) =>
      ok<Comparison>(user.api.get(`${KUNDALI}/comparisons/${x}/${y}`, { query: { bride } }));
    const one = await compare(a.id, b.id, a.id);
    expect((await compare(b.id, a.id, a.id)).categories).toEqual(one.categories);
    expect(one.categories.reduce((sum, { maximum }) => sum + maximum, 0)).toBe(36);
    for (const { score, maximum } of one.categories) {
      expect(score).toBeGreaterThanOrEqual(0);
      expect(score).toBeLessThanOrEqual(maximum);
    }
    const open = (await compare(a.id, b.id)).categories.filter(({ score }) => score === null);
    expect(open.map(({ code, reason }) => [code, reason])).toEqual([
      ['Varna', 'RolesNotGiven'],
      ['Vashya', 'RolesNotGiven'],
    ]);
  });

  test('refuses one profile twice and a bride who is not in the pair', async ({ user }) => {
    const [a, b] = [await user.profile(), await user.profile()];
    const refuse = async (x: string, y: string, bride?: string) =>
      (await answer<Problem>(400, user.api.get(`${KUNDALI}/comparisons/${x}/${y}`, { query: { bride } })))
        .detail;
    expect(await refuse(a.id, a.id)).toBe('same-profile');
    expect(await refuse(a.id, b.id, '00000000-0000-4000-8000-000000000000')).toBe('bride-not-in-pair');
  });

  test('finds no profile of someone else on either side', async ({ user }) => {
    const [mine, theirs] = [await user.profile(), await (await User.create()).profile()];
    await answer(404, user.api.get(`${KUNDALI}/comparisons/${mine.id}/${theirs.id}`));
    await answer(404, user.api.get(`${KUNDALI}/comparisons/${theirs.id}/${mine.id}`));
  });
});

test.describe('alerts and chart style', () => {
  test('alerts can be chosen and stopped', async ({ user }) => {
    const path = `${KUNDALI}/${(await user.profile()).id}/alerts`;
    const body = { eventTypes: ['jupiter-ingress', 'saturn-ingress'], channel: 'email' };
    await ok(user.api.request('PUT', path, { body }));
    expect(await ok(user.api.get(path))).toEqual({ subscriptions: [body] });
    await answer(204, user.api.request('DELETE', path));
    expect(await ok(user.api.get(path))).toEqual({ subscriptions: [] });
  });

  for (const [name, body] of [
    ['an unknown event', { eventTypes: ['x'], channel: 'email' }],
    ['no event', { eventTypes: [], channel: 'email' }],
    ['an unknown channel', { eventTypes: ['saturn-ingress'], channel: 'pigeon' }],
  ] as const)
    test(`${name} is refused and saves nothing`, async ({ user }) => {
      const path = `${KUNDALI}/${(await user.profile()).id}/alerts`;
      expect((await answer<Problem>(400, user.api.request('PUT', path, { body }))).detail).toContain(
        'invalid',
      );
      expect(await ok(user.api.get(path))).toEqual({ subscriptions: [] });
    });

  test('a chart style is saved; an unknown one or an old copy is refused', async ({ user }) => {
    const path = `${KUNDALI}/${(await user.profile()).id}/preferences`;
    const put = (chartStyle: string, revision: number) =>
      user.api.request('PUT', path, { body: { chartStyle, revision } });
    await answer(400, put('West', 0));
    await answer(400, put('East', 7));
    await ok(put('East', 0));
    expect(await answer(409, put('South', 0))).toMatchObject({
      detail: 'The preferences were changed elsewhere. Reload and try again.',
    });
    expect(await ok(user.api.get(path))).toMatchObject({ chartStyle: 'East', revision: 1 });
  });
});

test.describe('reports', () => {
  test('without document storage a report fails with a clear reason', async ({ user }) => {
    expect(await report(user, await user.kundali(), 'detailed', ['overview', 'yogas'])).toMatchObject({
      status: 'failed',
      downloadUrl: null,
      failures: [{ section: '', code: 'renderer-unavailable' }],
    });
  });

  for (const [name, variant, sections, message] of [
    ['an unknown variant', 'long', ['overview'], 'request is invalid'],
    ['no section', 'short', [], 'at least one section'],
    ['a section that a short report lacks', 'short', ['yogas'], "Section: 'yogas'"],
    ['an unknown section', 'short', ['x'], "Section: 'x'"],
  ] as const)
    test(`${name} is refused`, async ({ user }) => {
      const path = `${KUNDALI}/${(await user.profile()).id}/reports`;
      const call = user.api.request('POST', path, { body: { variant, sections, locale: null } });
      expect((await answer<Problem>(400, call)).detail).toContain(message);
    });
});

for (const [section, query, message] of [
  ['charts', { divisional: 5 }, 'Unknown divisional chart'],
  ['dashas', { system: 'x' }, 'Unknown dasha system'],
  ['dashas/periods', { path: '99' }, 'dot-separated'],
  ['dashas/periods', { path: 'a' }, 'dot-separated'],
  ['varshaphal', { year: 1700 }, 'after the birth year'],
  ['transits', { tz: 'Mars/Base' }, 'timezone is invalid'],
  ['karakas', { scheme: 'x' }, 'Unknown karaka scheme'],
  ['jaimini', { scheme: 'x' }, 'Unknown karaka scheme'],
  ['interpretations', { domain: 'x' }, 'domain is not one'],
] as const)
  test(`${section} refuses ${JSON.stringify(query)}`, async ({ user }) => {
    const path = `${KUNDALI}/${(await user.profile()).id}/sections/${section}`;
    expect((await answer<Problem>(400, user.api.get(path, { query }))).detail).toContain(message);
  });

for (const [name, query, message] of [
  ['a latitude past the pole', { latitude: 99, longitude: 1, tz: 'Asia/Kolkata' }, 'out of range'],
  ['an unknown time zone', { latitude: 9, longitude: 1, tz: 'Mars/Base' }, 'timezone is invalid'],
] as const)
  test(`ruling planets refuse ${name}`, async ({ user }) => {
    const call = user.api.get(`${KUNDALI}/kp/ruling-planets`, { query });
    expect((await answer<Problem>(400, call)).detail).toContain(message);
  });
