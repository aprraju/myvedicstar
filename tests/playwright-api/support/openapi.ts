import { OpenApiSchemas } from '@aprraju/api-test-kit';

import { noteBug } from './known-bugs.ts';

interface Schema {
  required?: string[];
}
export interface OpenApi {
  paths: Record<string, Record<string, unknown>>;
  components: { schemas: Record<string, Schema> };
}

/** Bug S3: the required values that the API leaves out when they are empty. Any other missing value is a new fault. */
const LEFT_OUT: Readonly<Record<string, readonly string[]>> = {
  KundaliAshtakavargaResponse: ['reason'],
  KundaliBhavasResponse: ['reason'],
  KundaliBirthDetailsResponse: ['windowStart', 'windowEnd'],
  KundaliChartPrecisionResponse: ['reason'],
  KundaliGocharGrahaResponse: ['bavBindus'],
  KundaliJaiminiResponse: ['reason'],
  KundaliKpPointResponse: ['planet', 'retrograde', 'house'],
  KundaliKpResponse: ['reason'],
  KundaliUpagrahasResponse: ['reason', 'timeBasedReason'],
  KundaliVarshaphalResponse: ['reason'],
  KundaliYogasResponse: ['reason'],
};

/** The same document, but the values of bug S3 may be left out. */
function withoutLeftOut(document: OpenApi): OpenApi {
  const copy = structuredClone(document);
  for (const [name, left] of Object.entries(LEFT_OUT)) {
    const schema = copy.components.schemas[name];
    if (schema?.required) schema.required = schema.required.filter((field) => !left.includes(field));
  }
  return copy;
}

/** Bug S4: these two have no offset, such as "06:30:00". The pattern is what the API gives instead. */
const NO_OFFSET: readonly { problem: string; field: string; pattern: RegExp }[] = [
  {
    problem: '/birth/time must match format "time"',
    field: 'time',
    pattern: /^([01]\d|2[0-3]):[0-5]\d:[0-5]\d$/,
  },
  {
    problem: '/birth/localMeanTime must match format "date-time"',
    field: 'localMeanTime',
    pattern: /^\d{4}-\d{2}-\d{2}T([01]\d|2[0-3]):[0-5]\d:[0-5]\d(\.\d{1,7})?$/,
  },
];

/** How an answer differs from the API's own document, without the known bugs, which are noted for the summary. */
export function schemaProblems(
  document: OpenApi,
  method: string,
  path: string,
  status: number,
  body: unknown,
) {
  const strict = new OpenApiSchemas(document).problems(method, path, status, body);
  if (strict.length === 0) return [];
  const problems = new OpenApiSchemas(withoutLeftOut(document)).problems(method, path, status, body);
  if (problems.length < strict.length) noteBug('S3');
  const { birth } = body as { birth?: Record<string, unknown> };
  const others = problems.filter(
    (problem) =>
      !NO_OFFSET.some((item) => item.problem === problem && item.pattern.test(String(birth?.[item.field]))),
  );
  if (others.length < problems.length) noteBug('S4');
  return others;
}
