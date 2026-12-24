import { compareWithOpenApi } from '@aprraju/api-test-kit';

import { routes } from '../endpoints.manifest.ts';
import { expect, ok, target, test } from '../support/fixtures.ts';
import { expectBug, type Bug } from '../support/known-bugs.ts';
import { schemaProblems, type OpenApi } from '../support/openapi.ts';
import { samples } from '../support/samples.ts';

const bugs: Readonly<Record<string, Bug>> = {
  'POST /api/v1/kundali/{profileId}/retry': 'S1',
  'DELETE /api/v1/vedic-profiles/{id}': 'S2',
};

test('the manifest lists every route of the API, and each has a sample', async ({ anonymous }) => {
  test.skip(target.name === 'live', 'The OpenAPI document has no public address');
  const document = await ok<OpenApi>(anonymous.get('/openapi/v1.json', { token: null }));
  expect(compareWithOpenApi(routes, document)).toEqual({ undeclared: [], missing: [] });
  expect(Object.keys(samples).sort()).toEqual(routes.map(({ method, path }) => `${method} ${path}`).sort());
});

for (const { method, path } of routes)
  test(`${method} ${path} answers as documented @smoke`, async ({ user, anonymous }) => {
    const { path: url, status = 200, query, body } = await samples[`${method} ${path}`]!(user);
    const response = await user.api.request(method, url, { ...(query && { query }), body });
    const bug = bugs[`${method} ${path}`];
    if (bug) {
      expect([status, 500]).toContain(response.status);
      expectBug(bug);
    }
    expect(response.status, response.text.slice(0, 400)).toBe(status);
    if (status === 204) {
      expect(response.text).toBe('');
      return;
    }
    expect(response.headers.get('content-type')).toContain(
      status < 400 ? 'application/json' : 'application/problem+json',
    );
    const document = await ok<OpenApi>(anonymous.get('/openapi/v1.json', { token: null }));
    expect(schemaProblems(document, method, path, status, response.json())).toEqual([]);
  });
