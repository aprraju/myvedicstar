import type { RequestOptions } from '@aprraju/api-test-kit';

import type { Location, Profile, Report } from './answers.ts';
import { answer, birth, ok, type User } from './fixtures.ts';

export interface Sample {
  readonly path: string;
  readonly status?: number;
  readonly query?: RequestOptions['query'];
  readonly body?: unknown;
}

export const place = (changes: Record<string, unknown> = {}) => ({
  city: 'Hyderabad',
  state: 'Telangana',
  country: 'India',
  countryCode: 'IN',
  postalCode: null,
  latitude: 17.39,
  longitude: 78.49,
  timeZone: 'Asia/Kolkata',
  ...changes,
});
export const email = {
  email: 'qa@example.com',
  phoneNumber: null,
  subject: 'QA',
  message: 'Sent by an automated test.',
  type: 'ContactUs',
};

export const addLocation = (user: User) =>
  ok<Location>(user.api.request('POST', '/api/v1/settings/locations', { body: place() }));

/** Asks for a report and waits until it is finished. */
export async function report(user: User, profile: Profile, variant = 'short', sections = ['overview']) {
  const path = `/api/v1/kundali/${profile.id}/reports`;
  const body = { variant, sections, locale: null };
  let current = await answer<Report>(202, user.api.request('POST', path, { body }));
  for (let tries = 0; !['ready', 'failed'].includes(current.status) && tries < 100; tries++) {
    await new Promise((resolve) => setTimeout(resolve, 100));
    current = await ok<Report>(user.api.get(`${path}/${current.reportId}`));
  }
  return current;
}

type Make = (user: User) => Promise<Sample>;
const plain = (path: string, rest: Omit<Sample, 'path'> = {}): Make => {
  return () => Promise.resolve({ path, ...rest });
};
const ofProfile =
  (suffix = '', rest: Omit<Sample, 'path'> = {}): Make =>
  async (user) => ({ path: `/api/v1/kundali/${(await user.kundali()).id}${suffix}`, ...rest });

/** One request for each route, with the data it needs. The key is the route's method and path. */
export const samples: Readonly<Record<string, Make>> = {
  'DELETE /api/v1/auth/account': plain('/api/v1/auth/account', { status: 204 }),
  'GET /api/v1/auth/account/export': plain('/api/v1/auth/account/export'),
  'POST /api/v1/auth/login': plain('/api/v1/auth/login'),
  'POST /api/v1/auth/logout': plain('/api/v1/auth/logout', { status: 204 }),
  'GET /api/v1/auth/profile': plain('/api/v1/auth/profile'),
  'PATCH /api/v1/auth/profile': plain('/api/v1/auth/profile', {
    body: { revision: 0, changes: { city: 'Austin' } },
  }),
  'POST /api/v1/auth/profile/sync': plain('/api/v1/auth/profile/sync'),
  'POST /api/v1/auth/userinfo': plain('/api/v1/auth/userinfo'),
  // Email is switched off, so a correct message is refused politely and nothing is sent.
  'POST /api/v1/email/send': plain('/api/v1/email/send', { status: 503, body: email }),
  'POST /api/email/send': plain('/api/email/send', { status: 503, body: email }),
  'GET /api/v1/kundali/capabilities': plain('/api/v1/kundali/capabilities'),
  'GET /api/v1/kundali/kp/ruling-planets': plain('/api/v1/kundali/kp/ruling-planets', {
    query: { latitude: 17.39, longitude: 78.49, tz: 'Asia/Kolkata', at: '2026-01-15T06:30:00Z' },
  }),
  'GET /api/v1/kundali/comparisons/{profileA}/{profileB}': async (user) => {
    const [a, b] = [await user.profile(), await user.profile({ dateOfBirth: '1988-03-04' })];
    return { path: `/api/v1/kundali/comparisons/${a.id}/${b.id}`, query: { bride: a.id } };
  },
  'GET /api/v1/kundali/{profileId}': ofProfile(),
  'GET /api/v1/kundali/{profileId}/alerts': ofProfile('/alerts'),
  'PUT /api/v1/kundali/{profileId}/alerts': ofProfile('/alerts', {
    body: { eventTypes: ['saturn-ingress'], channel: 'email' },
  }),
  'DELETE /api/v1/kundali/{profileId}/alerts': ofProfile('/alerts', { status: 204 }),
  'POST /api/v1/kundali/{profileId}/generations': ofProfile('/generations', { status: 202 }),
  'POST /api/v1/kundali/{profileId}/retry': ofProfile('/retry', { status: 409 }),
  'GET /api/v1/kundali/{profileId}/overview': ofProfile('/overview'),
  'GET /api/v1/kundali/{profileId}/preferences': ofProfile('/preferences'),
  'PUT /api/v1/kundali/{profileId}/preferences': ofProfile('/preferences', {
    body: { chartStyle: 'South', revision: 0 },
  }),
  'POST /api/v1/kundali/{profileId}/reports': ofProfile('/reports', {
    status: 202,
    body: { variant: 'short', sections: ['overview'], locale: null },
  }),
  'GET /api/v1/kundali/{profileId}/reports/{reportId}': async (user) => {
    const profile = await user.kundali();
    const { reportId } = await report(user, profile);
    return { path: `/api/v1/kundali/${profile.id}/reports/${reportId}` };
  },
  // A local API has no document storage, so its reports always fail and there is nothing to download.
  'GET /api/v1/kundali/{profileId}/reports/{reportId}/download': async (user) => {
    const profile = await user.kundali();
    const { reportId } = await report(user, profile);
    return { path: `/api/v1/kundali/${profile.id}/reports/${reportId}/download`, status: 404 };
  },
  ...Object.fromEntries(
    [
      ...['ashtakavarga', 'avakhada', 'avasthas', 'bala', 'basic-details', 'bhavas', 'charts', 'dashas'],
      ...['dashas/periods', 'friendship', 'gochar', 'interpretations', 'jaimini', 'karakas', 'kp', 'planets'],
      ...['remedies', 'transits', 'upagrahas', 'vargas', 'varshaphal', 'yogas'],
    ].map((section) => [
      `GET /api/v1/kundali/{profileId}/sections/${section}`,
      ofProfile(`/sections/${section}`),
    ]),
  ),
  'GET /api/v1/kundali/{profileId}/sections': ofProfile('/sections', {
    query: { include: 'planets,charts:9,varshaphal' },
  }),
  'GET /api/v1/settings': plain('/api/v1/settings'),
  'PUT /api/v1/settings': plain('/api/v1/settings', {
    body: { defaultTradition: 'telugu', defaultLocationId: null, revision: 0 },
  }),
  'GET /api/v1/settings/locations': plain('/api/v1/settings/locations'),
  'POST /api/v1/settings/locations': plain('/api/v1/settings/locations', { body: place() }),
  'DELETE /api/v1/settings/locations/{locationId}': async (user) => ({
    path: `/api/v1/settings/locations/${(await addLocation(user)).locationId}`,
  }),
  'GET /api/v1/vedic-profiles': plain('/api/v1/vedic-profiles'),
  'POST /api/v1/vedic-profiles': plain('/api/v1/vedic-profiles', { status: 201, body: birth() }),
  'GET /api/v1/vedic-profiles/{id}': async (user) => ({
    path: `/api/v1/vedic-profiles/${(await user.profile()).id}`,
  }),
  'PUT /api/v1/vedic-profiles/{id}': async (user) => {
    const { id, revision } = await user.profile();
    return { path: `/api/v1/vedic-profiles/${id}`, body: { ...birth({ name: 'QA Renamed' }), revision } };
  },
  'DELETE /api/v1/vedic-profiles/{id}': async (user) => ({
    path: `/api/v1/vedic-profiles/${(await user.profile()).id}`,
    status: 204,
  }),
};
