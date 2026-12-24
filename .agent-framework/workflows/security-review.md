# Workflow: Security Review

1. **Scope:** entry points, identities, trust boundaries, data classes and environments. Get permission before active testing. Never test production.
2. **Threats:** for each boundary, consider spoofing, tampering, repudiation, disclosure, denial of service and privilege gain.
3. **Review** (`security-reviewer`): authentication, authorization per object, input, output, secrets, logging, dependencies, AI use and infrastructure.
4. **Confirm** each finding with code evidence or a safe local test.
5. **Fix** (owning developer), with a test that proves the refusal.
6. **Recheck** (`security-reviewer`), then record residual risk for the owner to accept or reject.

If you find an exposed secret, stop, tell the owner without repeating its value, and recommend rotation.
