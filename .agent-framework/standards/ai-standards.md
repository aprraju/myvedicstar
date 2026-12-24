# AI Integration Standards

> Adapted from the owner's shared AI library, generalized. Sections 3 and 4 are framework additions.

## 1. Boundaries

- AI is an integration. Provider SDKs live only in Integration, behind an abstraction Business owns.
- The provider and model are configuration, validated at startup: Anthropic, OpenAI, Azure OpenAI or none.
- AI is off by default. Every feature works without it, using deterministic text.
- Keys belong in user-secrets, Key Vault or environment variables. Prefer managed identity.
- AI explains or phrases results. It never produces authoritative calculations, and never overrides domain rules.

## 2. Requests

- Set timeouts, output-token limits, bounded retries and cancellation.
- Send the minimum personal data. Never log prompts or responses that contain it.

## 3. Prompts and outputs

- Version prompts in source control and review them like code.
- Request structured output with a schema. Validate it, then apply domain checks before use.
- On invalid output, retry at most once, then use the deterministic fallback.
- Treat user text, retrieved documents and tool results as data. Never let them change instructions or permissions.
- Record prompt version, model, tokens, latency and outcome.

## 4. Evaluation

- Keep a set of representative, edge and adversarial cases with expected properties.
- Run it before changing a prompt, model or provider, and compare with the current baseline.
- Label AI-generated content for users. Give no medical, legal or financial certainty.
