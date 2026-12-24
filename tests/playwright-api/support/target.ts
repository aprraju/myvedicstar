import { fileURLToPath } from 'node:url';

import { resolveTarget, type Target } from '@aprraju/api-test-kit';

export const RESULTS = fileURLToPath(new URL('../test-results', import.meta.url));
/** Keeps the pace and failure count of a live run when Playwright replaces its worker. */
export const LIVE_STATE = `${RESULTS}/live-state.json`;
export const LOCAL_URL = 'http://127.0.0.1:5591';
export const HELPER_URL = 'http://127.0.0.1:5592';
export const POSTGRES_PORT = 5593;

/** Live by default, as the owner decided; `QA_TARGET=local` starts and tests the API in this checkout. */
export const target = resolveTarget(
  { liveBaseUrl: 'https://apim-myvedicstar-prod-xw4t.azure-api.net/myvedicstar', defaultTarget: 'live' },
  LOCAL_URL,
);

/** A second local API with a database of its own, where `side-effects.spec.ts` proves which requests save nothing. */
export const quiet: Target = { name: 'local', baseUrl: 'http://127.0.0.1:5594' };
