import { test } from '@playwright/test';

/** Faults in the product that were found by these tests and are not fixed yet. */
export const knownBugs = {
  S3: 'Answers leave out empty values that the OpenAPI document calls required.',
  S4: 'Two birth times in basic-details do not have the format that the OpenAPI document gives.',
} as const;
export type Bug = keyof typeof knownBugs;

/** Notes a known bug for the summary after the run, see reference-reporter.ts. */
export const noteBug = (bug: Bug) =>
  test.info().annotations.push({ type: `known-bug ${bug}`, description: knownBugs[bug] });
