---
name: entra-id
description: Implement or review Microsoft Entra ID and External ID sign-in, token validation, scopes and managed identity. Use for authentication and authorization work.
---

# Entra ID

Rules: `security-standards` and `infrastructure-standards` in `.agent-framework/standards/`.

## Model

- Clients (web, mobile) are public clients using authorization code with PKCE and no secret.
- The API exposes scopes and accepts only access tokens issued for it.
- Services use managed identity. CI uses federated credentials.

## API checks

- Validate issuer, audience, signature and expiry with the platform library.
- Require authentication by default through the fallback policy. Mark public endpoints explicitly.
- Check the scope or role, then check that the caller may access that specific object.
- Identify users by stable claims (`oid` with `tid`, or `sub`), never by email.
- Place rate limiting after authentication when limits are per user.

## Tests

No token, expired, wrong audience, wrong issuer, missing scope, another user's object, and success.

Check current parameters against Microsoft's documentation before changing an app registration or token setting.
