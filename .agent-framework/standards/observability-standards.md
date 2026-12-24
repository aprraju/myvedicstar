# Observability and Resilience Standards

> API logging, integration resilience, monitoring and health.
>
> Text between `source` markers is the owner's own instruction text, reused word for word from `standards/sources/`.
> Do not edit it here. See `docs/managing-agents.md`.

<!-- source:engineering-instructions lines=476-520 -->
# 7. API Logging

Use structured logging with consistent event names, fields, and appropriate log levels.

For every API request, capture appropriate operational information such as:
- UTC request timestamp.
- Local request timestamp when useful and unambiguous.
- Correlation ID / Trace ID.
- HTTP method.
- Endpoint/route template.
- Response status.
- Request duration.
- Client IP only where justified and privacy-compliant.
- User-Agent.
- Device/client information when reliably available and useful.
- Application version.
- Relevant, non-sensitive business context needed for diagnostics.
- Requested location or other domain input only when operationally necessary and privacy-safe.
- Latitude/longitude only at an appropriate privacy-safe precision and only when required.
- Requested timezone where relevant.
- Cache hit/miss where relevant.
- Calculation or processing duration where relevant.
- External integration duration where relevant.
- Authentication status where appropriate.

Do NOT log unnecessarily or in plain text:
- Passwords.
- Access tokens.
- Refresh tokens.
- API keys.
- Authentication headers.
- Cookies.
- Secrets.
- Full personal details or sensitive user-submitted data.
- Unnecessary precise location.
- Payment or other regulated information.

Implement structured redaction and data minimization. Logging must follow applicable privacy, security, and retention requirements.

Use correlation IDs / trace context across the complete request flow, for example:

API → Business → Calculation/Processing → Data → Integration

Do not trust arbitrary client-supplied correlation identifiers without validation. Use standard trace-context propagation where possible.

<!-- /source -->

<!-- source:engineering-instructions lines=521-549 -->
# 8. Integration Logging and Resilience

External integrations should log appropriate operational details, including:
- Correlation ID / Trace ID.
- Provider/system.
- Operation name.
- Request start time.
- Duration.
- HTTP status or messaging outcome.
- Success/failure.
- Retry count.
- Timeout/cancellation outcome where useful.

Do not log secrets or sensitive request/response data. If request/response bodies need to be logged for diagnostics, make logging configurable and implement field-level redaction.

Use resilient HTTP and messaging patterns, including as appropriate:
- Explicit timeouts.
- Cancellation support.
- Retry for transient failures only.
- Circuit breaker where appropriate.
- Bulkhead or concurrency limits where appropriate.
- Fallback or graceful degradation where appropriate.
- Idempotency for operations that may be retried.
- Dead-letter handling and poison-message handling for messaging.

Do not blindly retry non-transient failures. Respect provider rate limits and Retry-After guidance where applicable. Use bounded retries with backoff and jitter. Ensure retries do not create duplicate side effects.

Keep resilience policies appropriate to the operation and provider. Do not retry non-idempotent operations unless an idempotency mechanism makes retry safe.

<!-- /source -->

<!-- source:engineering-instructions lines=741-776 -->
# 17. Monitoring and Observability

Implement comprehensive observability using:

- Structured logs.
- Metrics.
- Distributed tracing.
- Health checks.
- Error tracking.
- Alerts and dashboards.
Support OpenTelemetry for vendor-neutral instrumentation where appropriate.

If deployed to Azure, consider:
- Application Insights.
- Azure Monitor.
- Log Analytics.

Important metrics include, as relevant:
- Request count.
- Error rate.
- Response latency (including percentiles).
- Business operation or calculation latency.
- Cache hit ratio.
- Cache miss ratio.
- Database latency.
- External provider latency.
- Integration failures.
- Retry and timeout counts.
- Queue depth and message processing latency.
- Background job success/failure.
- Resource utilization and saturation.

Propagate correlation and trace identifiers through all layers and external calls where supported. Use consistent metric names and avoid high-cardinality metric labels such as raw user IDs, request IDs, or arbitrary input values.

Health endpoints should distinguish liveness from readiness. Do not make liveness depend on every downstream service. Readiness should reflect whether the instance can safely accept the work it is expected to handle.

<!-- /source -->
