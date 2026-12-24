# Security Standards

> Authentication, authorization and OWASP-aligned controls.
>
> Text between `source` markers is the owner's own instruction text, reused word for word from `standards/sources/`.
> Do not edit it here. See `docs/managing-agents.md`.

<!-- source:engineering-instructions lines=688-705 -->
# 14. Authentication and Authorization

Design authentication using established standards and frameworks, such as:
- OAuth 2.0.
- OpenID Connect.
- JWT access tokens where appropriate.
Rules:
- Keep authentication provider details configurable and isolated from business logic.
- Support future identity providers as required, such as Google, Apple, Microsoft, email/password, or passwordless authentication.
- Use policy-based and claims-based authorization where appropriate.
- Enforce authorization at the API boundary and, where required, within business operations to protect non-HTTP entry points.
- Follow least-privilege principles.
- Validate token issuer, audience, signature, expiry, and other required claims.
- Use established identity libraries and providers.
- Never implement custom cryptography or token algorithms when established, reviewed frameworks exist.
- Never log tokens, credentials, or authentication headers.
- Do not treat authentication as authorization; a successfully authenticated user is not automatically permitted to perform every operation.

<!-- /source -->

<!-- source:engineering-instructions lines=777-806 -->
# 18. Security Standards

Follow current OWASP recommendations and secure development practices.

Implement, as appropriate:
- Input validation.
- Output encoding.
- Authentication.
- Authorization.
- Rate limiting.
- HTTPS.
- Secure HTTP headers.
- Secret management.
- Request-size limits.
- Dependency vulnerability scanning.
- Secure logging and redaction.
- PII minimization.
- API abuse protection.
- Protection against injection, cross-site scripting, CSRF, SSRF, insecure deserialization, and other relevant threats.
- Secure configuration and least-privilege access.
- Encryption in transit and at rest where required.

Use managed identities and secret-management platforms such as Azure Key Vault when deployed to Azure.

Never commit secrets, credentials, certificates, private keys, connection strings, or environment-specific sensitive values to source control.

Do not hard-code credentials or environment-specific URLs. Use secure configuration providers and validate required settings at startup.

Security must be considered at API, Business, Data, Integration, messaging, and infrastructure boundaries—not only in Controllers.

<!-- /source -->
