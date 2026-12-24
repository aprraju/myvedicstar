import { defineConfig } from '@playwright/test';

import { target } from './support/target.ts';

export default defineConfig({
  testDir: './specs',
  globalSetup: './support/global-setup.ts',
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  retries: 0,
  // Live: one request at a time. The client paces within one process, so there may be only one.
  workers: target.name === 'live' ? 1 : Number(process.env.QA_WORKERS ?? 4),
  timeout: target.name === 'live' ? 120_000 : 30_000,
  metadata: { target: target.name },
  outputDir: 'test-results/artifacts',
  reporter: [
    [process.env.CI ? 'dot' : 'list'],
    ['./support/reference-reporter.ts'],
    ['html', { open: 'never', outputFolder: 'playwright-report' }],
    ['json', { outputFile: 'test-results/results.json' }],
    ['junit', { outputFile: 'test-results/junit.xml' }],
  ],
});
