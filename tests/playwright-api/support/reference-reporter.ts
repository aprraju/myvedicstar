import { readFileSync } from 'node:fs';

import type { FullResult, Reporter, TestCase, TestResult } from '@playwright/test/reporter';

const KNOWN = new URL('../test-data/expected-results/known-differences.json', import.meta.url);

/** Says after the run what the reference data proved, so that a known difference is never mistaken for a pass. */
export default class ReferenceReporter implements Reporter {
  readonly #modules = new Map<string, Record<string, number>>();
  readonly #known = new Map<string, number>();
  readonly #bugs = new Map<string, string>();

  onTestEnd(_test: TestCase, result: TestResult) {
    for (const { type, description = '' } of result.annotations) {
      if (type.startsWith('known-difference '))
        this.#known.set(type.slice(17), (this.#known.get(type.slice(17)) ?? 0) + 1);
      if (type.startsWith('known-bug ')) this.#bugs.set(type.slice(10), description);
      if (type !== 'reference') continue;
      const { module, status, compared, match, nearBoundary, open } = JSON.parse(description);
      const name = `${module} (${status})`;
      const sum = this.#modules.get(name) ?? {
        cases: 0,
        compared: 0,
        match: 0,
        nearBoundary: 0,
        open: 0,
      };
      this.#modules.set(name, {
        cases: sum.cases! + 1,
        compared: sum.compared! + compared,
        match: sum.match! + match,
        nearBoundary: sum.nearBoundary! + nearBoundary,
        open: sum.open! + open,
      });
    }
  }

  onEnd(_result: FullResult) {
    if (this.#bugs.size > 0) console.log('\nKnown bugs seen, see README.md:');
    for (const [id, text] of [...this.#bugs].sort()) console.log(`  ${id}: ${text}`);
    if (this.#modules.size === 0) return;
    console.log('\nReference data ("candidate" means that no reviewer has approved it yet):');
    for (const [name, sum] of this.#modules)
      console.log(
        `  ${name}: ${sum.cases} cases, ${sum.match} of ${sum.compared} values match, ${sum.nearBoundary} too close to a boundary to judge${sum.open ? `, ${sum.open} not checked because the API does not offer them` : ''}`,
      );
    for (const [id, count] of [...this.#known].sort())
      console.log(`  known difference ${id}: ${count} values, see known-differences.json`);
    const listed = JSON.parse(readFileSync(KNOWN, 'utf8')) as { id: string; module: string }[];
    for (const { id, module } of listed)
      if (!this.#known.has(id) && [...this.#modules.keys()].some((name) => name.startsWith(module)))
        console.log(`  known difference ${id}: not seen. If all cases ran, remove it.`);
  }

  printsToStdio() {
    return false;
  }
}
