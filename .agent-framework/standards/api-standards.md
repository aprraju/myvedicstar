# API Standards

> REST design, thin controllers, versioning, validation, OpenAPI and responses.
>
> Text between `source` markers is the owner's own instruction text, reused word for word from `standards/sources/`.
> Do not edit it here. See `docs/managing-agents.md`.

<!-- source:engineering-instructions lines=45-139 -->
# 2. API Design and Implementation Standards

## 2.1 General API Standards
- Design RESTful APIs according to established HTTP and REST conventions.
- GraphQL may be used where there is a clear requirement; do not introduce GraphQL merely as an additional technology.
- Use appropriate HTTP methods, status codes, error responses, and API versioning.
- Create comprehensive API documentation with clear endpoint specifications.
- Design efficient request, response, and data contracts.
- Implement authentication, authorization, and security controls.
- Maintain backward compatibility when changing published API contracts wherever practical.
- Use pagination, filtering, and sorting for collection endpoints where appropriate.
- Apply request-size limits, rate limiting, and abuse protection where appropriate.
- Do not expose internal domain entities, persistence models, or implementation details through public API contracts.

## 2.2 Controller and Endpoint Design

Controllers must be thin HTTP adapters. Their responsibilities are limited to:
- HTTP routing and request binding.
- Coordinating API-boundary request validation.
- Performing appropriate API input sanitization.
- Enforcing or invoking authentication and authorization mechanisms.
- Calling the appropriate public Business Facade.
- Mapping API-specific request/response contracts where required.
- Returning HTTP responses and appropriate status codes.
- Providing Swagger/OpenAPI documentation.

Controllers must NOT:
- Contain business rules or business calculations.
- Access repositories directly.
- Access DbContext directly.
- Access the cache directly.
- Call external integrations directly.
- Implement persistence or transaction logic.
- Orchestrate internal business services.
- Contain provider-specific integration logic.

All business operations must go through the module's public Facade in its Business project.

Each controller action and method must perform one coherent responsibility—nothing unrelated, nothing redundant. Keep methods small, focused, readable, and testable. Extract reusable or complex logic into the appropriate layer rather than allowing controller methods to grow.

## 2.3 API Versioning and Routing

- API routes must be versioned.
- Use a consistent route convention such as v1/api/[controller] or the repository's established versioned route convention.
- Apply the same versioning policy consistently across all controllers.
- Do not mix versioned and unversioned routes without an explicit architectural reason.
- Keep API versioning independent from internal business implementation versions.

Example:
[ApiController]
[Route("v1/api/[controller]")]
public sealed class CustomerController : ControllerBase
{
}

## 2.4 Request Validation and Sanitization

- Validate required parameters, route values, query parameters, request bodies, and supported formats at the API boundary.
- Sanitize untrusted input where sanitization is appropriate.
- Do not confuse sanitization with business validation.
- Business rules and domain invariants must also be enforced within the Business layer; API validation must never be the only protection for business correctness.
- Use dedicated validators for complex or reusable validation rules.
- Keep controller-specific validation helpers private.
- Prefer a validation framework such as FluentValidation when appropriate and consistent with the existing solution.
- Return consistent, consumer-readable validation errors.
- Never rely solely on client-side validation.

## 2.5 Swagger / OpenAPI Documentation

Every public API endpoint must be accurately and comprehensively documented.

Document, as applicable:
- Endpoint purpose and description.
- HTTP method and route.
- Route, query, and header parameters.
- Request DTO/schema and field descriptions.
- Required and optional fields.
- Success response DTO/schema.
- Relevant HTTP status codes.
- Validation error responses.
- Business error responses.
- Authentication and authorization requirements.
- Examples of requests and responses where useful.

Swagger documentation must match the actual implementation and must not advertise response types or status codes that the endpoint does not return.

## 2.6 API Response Standards

- Return consistent, consumer-friendly response structures.
- Include appropriate metadata where useful, such as correlation/trace identifiers or pagination metadata.
- Use the correct HTTP status code for success, validation failure, missing resources, conflicts, authentication failures, authorization failures, and unexpected errors.
- Use RFC 7807 / RFC 9457 Problem Details conventions, as supported by the selected ASP.NET Core version and project standards.
- Do not expose internal exception details, stack traces, database information, secrets, or implementation details.
- Do not create multiple competing error response formats without a documented reason.

<!-- /source -->
