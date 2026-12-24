import { randomUUID } from 'node:crypto';

import { ApiClient, mask, type ApiResponse, type Target } from '@aprraju/api-test-kit';
import { expect, test as base } from '@playwright/test';

import { platformRoutes, routes } from '../endpoints.manifest.ts';
import type { Profile, View } from './answers.ts';
import { HELPER_URL, LIVE_STATE, target } from './target.ts';

export type BadToken = 'expired' | 'wrongAudience' | 'wrongIssuer' | 'wrongScope' | 'tampered';
export const badToken = (name: BadToken) =>
  (JSON.parse(process.env.QA_LOCAL_TOKENS ?? '{}') as Record<BadToken, string>)[name];

/** A live access token of the synthetic test user, for this run only. Never written to disk or a report. */
const liveToken = () => process.env.QA_LIVE_TOKEN;
const all = [...routes, ...platformRoutes];

export async function helper<T>(path: string): Promise<T> {
  const response = await fetch(HELPER_URL + path);
  if (!response.ok) throw new Error(`The helper server answered ${response.status} for ${path}.`);
  return (await response.json()) as T;
}

/** The status first, then the JSON. Shows the start of the answer when the status is another one. */
export async function answer<T = unknown>(status: number, call: Promise<ApiResponse>): Promise<T> {
  const response = await call;
  const { method, path } = response.route;
  expect(response.status, `${method} ${path}: ${mask(response.text.slice(0, 400))}`).toBe(status);
  return (response.text ? response.json() : undefined) as T;
}
export const ok = <T>(call: Promise<ApiResponse>) => answer<T>(200, call);

/** A synthetic birth. A `birthTime` of `null` leaves the time out. */
export const birth = (changes: Record<string, unknown> = {}) => {
  const { birthTime = '06:30:00', ...rest } = changes;
  return {
    name: 'QA Person',
    dateOfBirth: '1990-01-15',
    birthTimeMode: birthTime === null ? 'Unknown' : 'Known',
    birthTime,
    birthTimeFrom: birthTime,
    birthTimeTo: birthTime,
    timeAccuracyNote: null,
    locationName: 'Hyderabad',
    latitude: 17.39,
    longitude: 78.49,
    timezoneId: 'Asia/Kolkata',
    gender: 'Female',
    occupation: '',
    relationship: 'Other',
    customRelationship: 'Friend',
    ...rest,
  };
};

/** A new synthetic user of a local API, with a client that is signed in as them. */
export class User {
  readonly api: ApiClient;
  private constructor(api: ApiClient) {
    this.api = api;
  }

  static async create(where: Target = target): Promise<User> {
    const user = await User.unregistered(where);
    await ok(user.api.request('POST', '/api/v1/auth/login'));
    return user;
  }

  /** Has a valid token, but never signed in to the API. */
  static async unregistered(where: Target = target): Promise<User> {
    const id = randomUUID();
    const claims = { oid: id, sub: id, name: 'QA User', email: `qa-${id}@example.com` };
    const token = await helper<string>(`/qa/token?claims=${encodeURIComponent(JSON.stringify(claims))}`);
    return new User(new ApiClient({ target: where, routes: all, token: () => Promise.resolve(token) }));
  }

  profile(changes?: Record<string, unknown>) {
    return answer<Profile>(201, this.api.request('POST', '/api/v1/vedic-profiles', { body: birth(changes) }));
  }

  /** A profile with its Kundali generated. */
  async kundali(changes?: Record<string, unknown>) {
    const profile = await this.profile(changes);
    await answer<View>(202, this.api.request('POST', `/api/v1/kundali/${profile.id}/generations`));
    return profile;
  }
}

export const test = base.extend<
  {
    /** Local only: a user of this test alone, so that tests can run at the same time. */
    user: User;
    /** Calls the API as nobody; tests pass a token themselves when they need one. */
    anonymous: ApiClient;
    /** Live only: the synthetic test user. */
    live: ApiClient;
  },
  { client: ApiClient }
>({
  client: [
    // eslint-disable-next-line no-empty-pattern -- Playwright requires a destructured argument.
    async ({}, provide) => {
      const token = () => Promise.resolve(liveToken() ?? '');
      await provide(new ApiClient({ target, routes: all, token, stateFile: LIVE_STATE }));
    },
    { scope: 'worker' },
  ],
  // eslint-disable-next-line no-empty-pattern -- Playwright requires a destructured argument.
  user: async ({}, provide, testInfo) => {
    testInfo.skip(target.name === 'live', 'saves data, so it never runs on live');
    await provide(await User.create());
  },
  anonymous: ({ client }, provide) => provide(client),
  live: async ({ client }, provide, testInfo) => {
    testInfo.skip(target.name === 'local', 'only for live');
    testInfo.skip(!liveToken(), 'awaiting-live-sign-in: QA_LIVE_TOKEN is not set');
    await provide(client);
  },
});

export { expect, target };
