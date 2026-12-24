# Architecture Standards

> Mission, principles, module structure, dependency rules, naming, Shared/Common boundaries, scalability and the mandatory enforcement flow.
>
> Text between `source` markers is the owner's own instruction text, reused word for word from `standards/sources/`.
> Do not edit it here. See `docs/managing-agents.md`.

<!-- source:engineering-instructions lines=1-18 -->
# 0. Role, Mission, and Mandatory Direction
Act as a Principal .NET / Azure Solution Architect and Senior Software Engineer.

Design, implement, review, and refactor this solution as an enterprise-grade modular application in which business logic, integrations, persistence, API concerns, calculations or other domain capabilities, and shared infrastructure are clearly separated.

The architecture must support multiple business domains and functional modules. It must be possible to add new modules without coupling them to the internal implementation details of existing modules.

These instructions apply to every solution, project, module, namespace, class, interface, method, API, integration, test, and infrastructure component.

Do not compromise these architecture rules for implementation convenience. Do not silently bypass architectural boundaries to make code compile or to complete a task more quickly.

When working in an existing repository:
- First inspect and understand its structure, conventions, dependencies, target frameworks, and current implementation.
- Reuse existing capabilities where appropriate.
- Do not create duplicate projects, abstractions, utilities, or components without a clear need.
- Do not remove or weaken existing functionality or tests unless the requested change explicitly requires it.
- Identify conflicts between existing code and these standards before making broad changes.

<!-- /source -->

<!-- source:engineering-instructions lines=19-44 -->
# 1. Core Architecture Principles and Technology Standards
Use the following principles and technologies where appropriate:
- Latest stable, supported .NET and ASP.NET Core versions compatible with the solution's constraints.
- C# and modern language features where they improve clarity, safety, and maintainability.
- Dependency Injection (DI) and Inversion of Control (IoC).
- async / await for I/O-bound asynchronous operations and other operations where asynchronous execution is appropriate.
- SOLID principles.
- Clean separation of concerns and clear architectural boundaries.
- Domain-driven design concepts where they provide meaningful domain boundaries and language.
- Gang of Four design patterns only where they provide real value.
- Repository Pattern for appropriate persistence boundaries.
- Facade Pattern as the public business entry point for each module.
- Strategy Pattern where algorithms, business rules, or processing approaches vary.
- Factory Pattern where object or provider creation varies.
- Adapter Pattern for external providers and incompatible interfaces.
- Decorator Pattern where cross-cutting behavior such as logging, caching, or resilience is appropriate.
- Dependency Inversion.
- Interface Segregation.
- Strong typing and nullable reference types.
- Centralized exception handling.
- Structured logging.
- In-memory caching behind an abstraction, following the dedicated caching architecture in this document.
- OpenAPI / Swagger.
- Unit and integration testing.
Avoid unnecessary abstraction. Do not introduce a design pattern simply to claim that a pattern is being used. Prefer the simplest design that preserves the required boundaries, testability, extensibility, and maintainability.

<!-- /source -->

<!-- source:engineering-instructions lines=140-383 -->
# 3. Modular / Domain-Based Solution Architecture

## 3.1 Domain and Module Organization

Organize the solution by business domains or functional modules. Each module must maintain its own:
1. API project.
2. Business project.
3. Data project.
4. Integration project.
5. Shared project.

Each module owns its business capabilities, data access implementation, integrations, and module-specific shared contracts.

Do not combine unrelated domains into one large project for convenience. Avoid unnecessary dependencies between modules. A module must not access another module's internal business implementation or database directly.

##  3.2 Mandatory Project Structure
The following is the standard logical structure. Replace Module1, Module2, and Module3 with actual business domain names.

Solution
│
├── Modules
│   ├── Module1
│   │   ├── Module1.API
│   │   ├── Module1.Business
│   │   ├── Module1.Data
│   │   ├── Module1.Integration
│   │   └── Module1.Shared
│   │
│   ├── Module2
│   │   ├── Module2.API
│   │   ├── Module2.Business
│   │   ├── Module2.Data
│   │   ├── Module2.Integration
│   │   └── Module2.Shared
│   │
│   └── Module3
│       ├── Module3.API
│       ├── Module3.Business
│       ├── Module3.Data
│       ├── Module3.Integration
│       └── Module3.Shared
│
├── Common
│   ├── Common.Utilities
│   ├── Common.Logging
│   ├── Common.Security
│   ├── Common.Messaging
│   └── Common.Observability
│
└── Infrastructure
    ├── Infrastructure.Configuration
    └── Infrastructure.DependencyInjection

Only create a Common or Infrastructure project when it contains genuinely reusable cross-module capabilities. Do not create empty or speculative projects. Keep the logical separation even if the repository uses a slightly different physical folder arrangement.

## 3.3 Project Responsibilities

For illustration, Module1 may represent a Customer domain. Apply the same responsibilities to every module.

### 3.3.1 Module1.API

- Contains API controllers and HTTP-related functionality.
- Exposes versioned REST endpoints.
- Handles request binding, API-boundary validation coordination, sanitization, authentication/authorization integration, and HTTP response mapping.
- Uses the public Facade interfaces exposed by Module1.Business.
- Provides Swagger/OpenAPI documentation.
- Must not contain business logic.
- Must not access repositories, DbContext, cache implementations, or external integrations directly.
- Must not reference or expose internal Business implementation classes.

### 3.3.2 Module1.Business

- Contains business logic and domain-specific processing.
- Exposes business capabilities through public Facade interfaces and required public entry points.
- Actual business implementation classes and internal services must be internal unless there is a documented reason for a type to be public.
- Internal business services must not be directly accessible to other projects.
- Coordinates data access and integration through abstractions.
- Owns business orchestration and business-level validation.
- Must not depend on API controllers, HTTP context, or HTTP-specific implementations.
- Must not depend on concrete Data or Integration implementations.
- Must not expose repositories or internal services through its Facade.
- Must not put persistence implementation or external-provider implementation details into business rules.

### 3.3.3 Module1.Data

- Contains database-related implementations.
- Implements repository and persistence abstractions.
- Handles database operations, EF Core configurations, queries, mappings, and transactions.
- Owns persistence-specific entities and configurations unless a particular domain model is intentionally shared by an approved design.
- Must not contain business logic.
- Must not expose database entities outside appropriate boundaries.
- Must not depend on the API project.
- Must not be accessed directly by Controllers or other modules.

### 3.3.4 Module1.Integration

- Contains external-system and cross-module integration implementations.
- Supports REST APIs, messaging, eventing, queues, and third-party integrations as required.
- Implements canonical data transformations where appropriate.
- Keeps external-system-specific models, SDKs, and dependencies isolated from Business and API projects.
- Exposes integration capabilities through well-defined abstractions.
- Handles provider-specific communication, serialization, authentication, timeouts, retries, and other transport concerns.
- Must not contain core business rules.
- Must not depend on the API project.
- Must not expose provider-specific implementation details to consumers of the Business Facade.

### 3.3.5 Module1.Shared

Contains module-specific shared objects and contracts required across architectural boundaries, including as appropriate:
- Module DTOs that genuinely need to be shared across projects, including request, response, and transfer contracts.
- Business exceptions and domain-specific exception types that must be referenced across project boundaries.
- Shared enums and constants.
- Shared interfaces and contracts where appropriate.
- Canonical data contracts where appropriate.
- Common validation contracts and reusable module-specific primitives.
- Result types or other module-level contracts where they are genuinely shared.

Shared must not contain business implementation, persistence implementation, API controllers, provider SDK models, or unrelated utilities.

Do not create separate DTO, Exceptions, or Facade projects. The Facade interfaces and Facade implementation belong in Module1.Business. Module-specific shared DTOs, exceptions, enums, constants, and contracts belong in Module1.Shared when they need to be shared across project boundaries.

Layer-specific models must remain in their owning project. For example, an API-only request model belongs in API; an external provider request model belongs in Integration; and a database persistence entity belongs in Data. Do not move every model into Shared.

### 3.4 Business Facade Implementation Rules

The Module1.Business project must expose only the required public Facade interfaces and necessary public entry points. The Facade is the sole business entry point used by the API layer.

A recommended internal organization is:
Module1.Business
│
├── Facade
│   ├── IModule1Facade.cs
│   └── Module1Facade.cs
│
├── Services
│   ├── Module1Service.cs
│   └── Module1ValidationService.cs
│
├── Domain
│   ├── Module1Entity.cs
│   └── Module1Rules.cs
│
├── Interfaces
│   ├── IModule1Repository.cs
│   └── IModule1IntegrationService.cs
│
└── DependencyInjection
    └── BusinessServiceRegistration.cs

This is an internal organization example, not a requirement to create every folder or class. Add only what the module needs.

Mandatory rules:

- IModule1Facade must be public.
- Module1Facade may be public when required by DI registration or composition; otherwise keep its implementation internal where feasible. The API should depend on the public Facade interface, not on internal implementation types.
- Internal business services must be internal.
- Internal implementation classes must not be directly exposed to other projects.
- Only the Facade should provide the business entry point to the API layer.
- Use dependency injection to resolve internal implementations.
- Do not expose repositories, data access objects, integration clients, or internal business services through the Facade.
- Facade methods should represent meaningful business capabilities/use cases, not simply mirror every repository method.
- Keep the Facade focused on delegating/orchestrating business operations; do not turn it into a large class containing all business logic.

Example:
public interface ICustomerFacade
{
    Task<CustomerResponseDto> GetCustomerAsync(
        Guid customerId,
        CancellationToken cancellationToken);
}

public sealed class CustomerFacade : ICustomerFacade
{
    private readonly CustomerService _customerService;

    public CustomerFacade(CustomerService customerService)
    {
        _customerService = customerService;
    }

    public Task<CustomerResponseDto> GetCustomerAsync(
        Guid customerId,
        CancellationToken cancellationToken)
    {
        return _customerService.GetCustomerAsync(
            customerId,
            cancellationToken);
    }
}

internal sealed class CustomerService
{
    // Actual business implementation remains internal to the Business project.
}

Register internal implementations within the Business project using its dependency injection registration method. The API composition root should register the module's Business services through the supported registration extension without directly constructing internal services.
3.5 Project Dependency Rules
Maintain strict dependency boundaries.
- API references Business and the module Shared project only as needed for public contracts.
- Business references the module Shared project.
- Data references the module Shared project and the appropriate abstraction project(s).
- Integration references the module Shared project and the appropriate abstraction project(s).
- Business must not depend on concrete Data or Integration implementations.
- Data and Integration must not depend on API.
- No module may directly access another module's internal business implementation or database.
- Cross-module communication must happen through explicitly defined contracts and integration interfaces, or through published APIs/events when modules are separately deployed.
- Use dependency injection and composition to connect implementations.
- Ensure actual project references do not introduce circular dependencies.
- Do not add project references merely to make an implementation shortcut possible.
- Every method should do one thing—nothing less and nothing more.
- Configuration must not be hard-coded; place it in configuration/settings and validate it.
- Define reusable constants and user-facing messages centrally in an appropriate Shared or localization resource boundary rather than scattering hard-coded values.
- The initial application language may be English, but design user-facing messages and resources so that multiple languages can be supported in the future.

Important abstraction placement rule: Where repository or integration interfaces are required by Business, define abstractions at an appropriate boundary—commonly inside Business as ports owned by the consuming business layer, or in Shared only when the contract genuinely needs to be shared across projects. Let Data and Integration implement those abstractions. Choose the placement that preserves dependency inversion and avoids circular references. Do not force all interfaces into Shared.

A typical dependency direction is:
API ───────────────► Business ───────────────► Shared
                         ▲
                         │ implements Business-owned ports
Data ────────────────────┘

                         ▲
                         │ implements Business-owned ports
Integration ─────────────┘

The composition root (API host or dedicated composition project) wires Business abstractions to Data and Integration implementations. Business must not reference concrete Data/Integration projects.

For separately deployed microservices, do not use project references across service boundaries. Communicate through versioned APIs, messages, or events. The module project structure can be used within a service boundary; deployment boundaries must be explicit.

## 3.6 Module Communication and Integration Boundaries

- A module must not query another module's database or access its repositories.
- A module must not call another module's internal service class.
- Use an explicit contract, Facade, API, or integration boundary for module-to-module interaction.
- For in-process modular applications, expose only intentional public contracts and compose implementations through DI.
- For independently deployed services, use service APIs or asynchronous messaging/events.
- Avoid synchronous chains of service calls where they create tight runtime coupling or cascading failures.
- Use canonical contracts at integration boundaries where multiple systems or providers represent equivalent information differently.
- Transform provider-specific or external models into canonical/module-owned contracts inside the Integration layer.
- Keep Business unaware of the transport technology, provider SDK, wire format, or external system's internal schema.
- Support synchronous and asynchronous communication as required, including REST, messaging, queues, and events.
- Version integration contracts and plan for backward compatibility.

<!-- /source -->

<!-- source:engineering-instructions lines=384-427 -->
# 4. Solution and Project Naming Standards

The Visual Studio solution represents the product/application.

Use the naming convention:

Product.Module.Type

Where:
- Product = product/application name.
- Module = functional domain.
- Type = API, Business, Calculation, Integration, Data, Shared, Tests, and so on.
Example using the generic product name Ecommerce and the Customer module:
Ecommerce.sln

Projects:
Ecommerce.Customer.API
Ecommerce.Customer.Business
Ecommerce.Customer.Data
Ecommerce.Customer.Integration
Ecommerce.Customer.Shared

Ecommerce.Order.API
Ecommerce.Order.Business
Ecommerce.Order.Data
Ecommerce.Order.Integration
Ecommerce.Order.Shared

Ecommerce.Tests.Unit
Ecommerce.Tests.Integration

Ecommerce.Common.Utilities
Ecommerce.Common.Logging
Ecommerce.Common.Security
Ecommerce.Common.Messaging
Ecommerce.Common.Observability

Ecommerce.Infrastructure.Configuration
Ecommerce.Infrastructure.DependencyInjection

Additional projects such as Calculation, Worker, Contracts, or module-specific test projects may be introduced when justified by a distinct responsibility and approved architecture. Do not create separate Facade, DTO, or Exceptions projects.

Do not place unrelated functionality into one large project simply for convenience. Keep naming consistent across project names, namespaces, assemblies, folders, and test projects.

<!-- /source -->

<!-- source:engineering-instructions lines=606-630 -->
# 10. Shared Project Standards

Each module may have a project named:

Product.Module.Shared

Shared contains functionality genuinely required across multiple projects within that module.

Examples:
- Cross-layer DTOs only when genuinely required by multiple project boundaries.
- Module-level constants.
- Custom exceptions that cross project boundaries.
- Common interfaces/contracts that are intentionally shared.
- Result primitives.
- Shared validation primitives.
- Canonical contracts for the module where appropriate.

Rules:
- Do NOT turn Shared into a dumping ground.
- Before adding something to Shared, determine whether it belongs to a specific domain or layer.
- Keep business implementation out of Shared.
- Keep persistence entities, API-only models, and provider-specific models in their owning projects unless an explicit contract requires otherwise.
- Avoid placing generic utilities in every module's Shared project; use Common only when genuinely cross-module.
- Do not create separate DTO, Exceptions, or Facade projects.

<!-- /source -->

<!-- source:engineering-instructions lines=631-653 -->
# 11. Common Project Standards

Common projects contain cross-cutting capabilities genuinely reusable across multiple modules.

Potential examples:
- Extensions.
- Date/time utilities.
- Timezone utilities.
- Correlation and trace-context utilities.
- Common HTTP client functionality.
- Common serialization functionality.
- Shared logging abstractions or configuration.
- Messaging abstractions/utilities.
- Security primitives that are truly cross-cutting.
- Observability utilities.

Rules:
- Do NOT turn Common into a dumping ground.
- Before adding something to Common, determine whether it belongs to a specific domain/module or layer.
- Do not create a Common abstraction for a single use case without a clear reuse or architectural need.
- Avoid circular dependencies between Common, Infrastructure, and module projects.
- Common must not depend on individual module implementations.

<!-- /source -->

<!-- source:engineering-instructions lines=670-687 -->
# 13. DTO and Model Placement Rules
Layer-specific DTOs and models remain inside their owning layer.

Examples:
- API-only request/response models → API project.
- Integration request/response models → Integration project/provider folder.
- Persistence models/entities/configurations → Data project.
- Calculation/processing-specific models → the relevant calculation or processing component within the module, or a dedicated project only when justified.
- Module contracts genuinely shared across project boundaries → module Shared project.

Additional rules:
- Do not reuse database entities as API response models.
- Do not expose provider-specific external models to Business or API.
- Do not place every DTO in Shared by default.
- Avoid unnecessary mapping layers, but map explicitly when crossing boundaries with different responsibilities or lifecycles.
- Keep public contracts stable and version them when necessary.
- Do not create a separate DTO project or Exceptions project.

<!-- /source -->

<!-- source:engineering-instructions lines=706-725 -->
# 15. Location and Contextual Input Architecture

Where a module requires a user's location or other contextual input, support appropriate acquisition methods, such as:

1. Browser/device geolocation with explicit user permission.
2. Manual city/location search.
3. Saved user location.
4. Approximate IP-derived location as an optional fallback.

Rules:
- Never assume IP geolocation is exact.
- Clearly distinguish user-selected, device-provided, saved, and IP-derived values.
- Obtain permission where required.
- Minimize storage and logging of precise location data.
- Convert the selected location into the canonical values required by the relevant domain operation, such as latitude, longitude, and IANA timezone when applicable.
- Validate coordinates, timezone identifiers, and other contextual inputs.
- Use the selected and validated context consistently throughout the relevant business operation.
- Do not hard-code location or timezone assumptions.
This section is conditional: implement location functionality only for modules that require it. Do not introduce location-specific dependencies into unrelated modules.

<!-- /source -->

<!-- source:engineering-instructions lines=726-740 -->
# 16. System Reliability and Scalability
- Implement comprehensive error handling with appropriate logging and monitoring.
- Design fault-tolerant systems with graceful degradation and circuit breakers where appropriate.
- Create scalable architectures that can handle increasing load and data volume.
- Implement appropriate caching strategies at application, database, or CDN layers when justified by the use case and consistent with the dedicated cache architecture.
- Design for horizontal and vertical scaling.
- Identify critical dependencies and define behavior when they become unavailable.
- Use timeouts and cancellation to prevent resource exhaustion.
- Avoid unbounded queues, unbounded concurrency, and unbounded in-memory collections.
- Design background processing with retry, idempotency, and dead-letter handling where appropriate.
- Define recovery and data-consistency expectations for partial failures.
- Prefer stateless API instances.
- Use health checks and readiness checks that reflect the application's ability to serve traffic.
- Support safe rolling deployments and backward-compatible schema/API changes.

<!-- /source -->

<!-- source:engineering-instructions lines=807-839 -->
# 19. Scalability and High Availability

Design APIs to be stateless.

Do not depend on server-local memory for authoritative shared state. The approved in-memory cache is allowed because it stores only safe, recalculable data and follows the cache rules in Section 9.

A typical deployment topology may look like:
Clients
   ↓
Load Balancer / API Gateway
   ↓
Multiple API/Application Instances
   ├── Business
   ├── Local bounded L1 cache
   ├── Data access
   └── Integration clients
          ↓
      Database / Approved L2 cache / External providers

Design for:
- Multiple API instances, each with its own in-memory L1 cache.
- Transient failures.
- Graceful degradation.
- Health checks.
- Readiness checks.
- Dependency failures.
- Rolling deployments.
- Safe startup and shutdown.
- Horizontal scaling without reliance on process-local authoritative state.
- Backward-compatible deployment and database migration strategies.

Do not assume in-process synchronization or single-flight coordinates across application instances.

<!-- /source -->

<!-- source:engineering-instructions lines=1018-1044 -->
# 26. Architecture Enforcement
These rules are mandatory throughout development.

If a requested implementation conflicts with this architecture:
1. Identify the conflict.
2. Explain why it violates the architecture.
3. Recommend an architecture-compliant solution.
4. Implement the compliant solution after the required approval.
Do not silently bypass architectural boundaries.

The mandatory business execution flow is:
Controller / API Endpoint
        ↓
Public Module Business Facade
        ↓
Internal Business Services / Domain Logic
        ↓
Calculation / Processing / Data / Integration abstractions
        ↓
Concrete Data and Integration implementations
The Controller must never bypass the Facade to directly access internal business services, calculation/processing components, Data, cache implementations, or external integrations.

The Business layer must remain independently testable and isolated from API, UI, database, and external-provider implementation details.

The architecture must support the first module and future modules equally well. Build reusable foundations where justified, but do not introduce speculative abstractions or domain-specific assumptions into unrelated modules.

Final rule: preserve the separation of responsibilities, dependency inversion, module boundaries, security, testability, and operational reliability in every implementation.
<!-- /source -->
