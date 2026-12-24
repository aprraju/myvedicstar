import { OpenApiSchemas } from '@aprraju/api-test-kit';

import { noteBug } from './known-bugs.ts';

interface Schema {
  type?: string | string[];
  oneOf?: Schema[];
  required?: string[];
  properties?: Record<string, Schema>;
}
export interface OpenApi {
  paths: Record<string, Record<string, unknown>>;
  components: { schemas: Record<string, Schema> };
}

const mayBeNull = (schema?: Schema): boolean =>
  !!schema && ([schema.type].flat().includes('null') || !!schema.oneOf?.some(mayBeNull));

/** Bug S3: the same document, but a value that may be null may also be left out. */
function withOptionalNulls(document: OpenApi): OpenApi {
  const copy = structuredClone(document);
  for (const schema of Object.values(copy.components.schemas))
    if (schema.required)
      schema.required = schema.required.filter((name) => !mayBeNull(schema.properties?.[name]));
  return copy;
}

/** Bug S4: "06:30" and a local time without an offset. */
const WRONG_FORMAT = [
  '/birth/time must match format "time"',
  '/birth/localMeanTime must match format "date-time"',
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
  const problems = new OpenApiSchemas(withOptionalNulls(document)).problems(method, path, status, body);
  if (problems.length < strict.length) noteBug('S3');
  const others = problems.filter((problem) => !WRONG_FORMAT.includes(problem));
  if (others.length < problems.length) noteBug('S4');
  return others;
}
