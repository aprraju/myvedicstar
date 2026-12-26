import type { Route } from '@aprraju/api-test-kit';

/** Requests a minute, from ApiProtection:RateLimiting in src/MyVedicStar.API/appsettings.json. */
const STANDARD = 180;
const EXPENSIVE = 20;

const route = (method: Route['method'], effect: Route['effect'], limitPerMinute = STANDARD) => {
  return (path: string): Route => ({ method, path: `/api/v1${path}`, effect, limitPerMinute });
};
const read = route('GET', 'read');
const calculate = route('GET', 'read', EXPENSIVE);
/** A GET that saves its result, so never on live. */
const store = route('GET', 'read-stores', EXPENSIVE);
const unproven = route('GET', 'unproven');
const post = route('POST', 'write');
const put = route('PUT', 'write');
const remove = route('DELETE', 'write');

const kundali = '/kundali/{profileId}';

/** Every business route. `contract.spec.ts` compares this list with the API's own OpenAPI document. */
export const routes: readonly Route[] = [
  route('DELETE', 'write', EXPENSIVE)('/auth/account'),
  calculate('/auth/account/export'),
  post('/auth/login'),
  post('/auth/logout'),
  read('/auth/profile'),
  route('PATCH', 'write')('/auth/profile'),
  post('/auth/profile/sync'),
  post('/auth/userinfo'),

  route('POST', 'sends-email')('/email/send'),
  { method: 'POST', path: '/api/email/send', effect: 'sends-email' },

  read('/kundali/capabilities'),
  calculate('/kundali/kp/ruling-planets'),
  store('/kundali/comparisons/{profileA}/{profileB}'),
  read(kundali),
  read(`${kundali}/alerts`),
  put(`${kundali}/alerts`),
  remove(`${kundali}/alerts`),
  post(`${kundali}/generations`),
  post(`${kundali}/retry`),
  calculate(`${kundali}/overview`),
  read(`${kundali}/preferences`),
  put(`${kundali}/preferences`),
  route('POST', 'write', EXPENSIVE)(`${kundali}/reports`),
  unproven(`${kundali}/reports/{reportId}`),
  unproven(`${kundali}/reports/{reportId}/download`),
  ...[
    'ashtakavarga',
    'avakhada',
    'avasthas',
    'bala',
    'basic-details',
    'bhavas',
    'charts',
    'dashas',
    'dashas/periods',
    'friendship',
    'gochar',
    'interpretations',
    'jaimini',
    'karakas',
    'kp',
    'planets',
    'remedies',
    'transits',
    'upagrahas',
    'vargas',
    'yogas',
  ].map((section) => calculate(`${kundali}/sections/${section}`)),
  store(`${kundali}/sections/varshaphal`),
  // Can include varshaphal, which is saved.
  store(`${kundali}/sections`),

  read('/settings'),
  put('/settings'),
  read('/settings/locations'),
  post('/settings/locations'),
  remove('/settings/locations/{locationId}'),

  read('/vedic-profiles'),
  post('/vedic-profiles'),
  read('/vedic-profiles/{id}'),
  put('/vedic-profiles/{id}'),
  remove('/vedic-profiles/{id}'),
];

export const platformRoutes: readonly Route[] = ['/health/live', '/health/ready', '/openapi/v1.json'].map(
  (path) => ({ method: 'GET', path, effect: 'read', internalOnly: true }),
);
