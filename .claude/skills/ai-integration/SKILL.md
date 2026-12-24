---
name: ai-integration
description: Add or change language-model features with structured output, validation, fallback and evaluation. Use for prompts, providers and AI-generated content.
---

# AI Integration

Rules: `ai-standards` in `.agent-framework/standards/`.

1. Write the deterministic result first. It is the fallback and the comparison baseline.
2. Define the output schema and domain checks in Business, and the provider adapter in Integration.
3. Build the prompt from calculated facts. Mark user text clearly as data.
4. Validate the schema, then check that every claim traces to a supplied fact.
5. Set limits for tokens, time, retries and concurrency.
6. Test malformed output, refusal, truncation, timeout, rate limit, injection and AI disabled.
7. Run the evaluation set, and record quality, latency and cost with the prompt version.

Check model names, parameters and prices in the provider's current documentation.
