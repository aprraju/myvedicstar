# Coding Standards

> Exceptions, static classes, coding practices, dependency injection, configuration, documentation and method responsibility.
>
> Text between `source` markers is the owner's own instruction text, reused word for word from `standards/sources/`.
> Do not edit it here. See `docs/managing-agents.md`.

<!-- source:engineering-instructions lines=447-475 -->
# 6. Global Error Handling and Exception Standards

Prefer centralized ASP.NET Core exception handling middleware or IExceptionHandler rather than repetitive try/catch blocks inside every Controller action.

Business and lower layers should throw meaningful custom exceptions that represent the failure at the appropriate abstraction level.

Examples include:
- ValidationException
- BusinessRuleException
- ResourceNotFoundException
- CalculationException or another domain-operation-specific exception where relevant
- IntegrationException
- DataAccessException
- CacheException

Place module-specific exception types in the module's Shared project when they must be referenced across project boundaries. Keep implementation-only exceptions internal to the project that owns them.

Rules:
- Map exceptions centrally to appropriate HTTP status codes and Problem Details responses.
- Preserve the original exception as the inner exception when wrapping it.
- Do not swallow exceptions silently.
- Do not use exceptions for ordinary control flow.
- Log exceptions once at an appropriate boundary; avoid duplicate logging at every layer.
- Include correlation/trace identifiers in error responses where appropriate.
- Return safe, actionable error messages to API consumers.
- Never expose stack traces, database details, connection strings, internal service names, credentials, tokens, or implementation details to API consumers.
- Controllers must not contain repetitive exception-handling code.
- Do not catch an exception unless the code can meaningfully handle it, translate it, add useful context, or perform required cleanup.

<!-- /source -->

<!-- source:engineering-instructions lines=654-669 -->
# 12. Static Class Standards

Use static classes only where appropriate.

Good candidates include:
- Constants.
- Pure utility functions.
- Extension methods.
- Deterministic helpers without dependencies or mutable state.

Do NOT make business services, repositories, integrations, calculation engines, or cache services static merely for convenience.

Prefer Dependency Injection for services requiring dependencies, configuration, logging, testing, lifecycle management, or replacement.

Avoid mutable static state. Static classes must not become a hidden service locator or global state container.

<!-- /source -->

<!-- source:engineering-instructions lines=882-916 -->
# 21. Coding Standards and Best Practices

Apply these rules to EVERY solution, project, layer, module, namespace, class, interface, and method.
- Classes must have one primary responsibility.
- Methods must perform one coherent operation.
- Prefer small, composable components.
- Use descriptive names that communicate intent.
- Keep public APIs small and intentional.
- Prefer immutability for value objects and data contracts where practical.
- Use nullable reference types and handle nullability intentionally.
- Use appropriate access modifiers; default to the least visibility needed.
- Dispose resources correctly and use IDisposable / IAsyncDisposable appropriately.
- Use CancellationToken throughout asynchronous call chains where appropriate.
- Avoid blocking asynchronous code with .Result, .Wait(), or equivalent sync-over-async patterns.
- Use ConfigureAwait according to modern .NET application requirements rather than mechanically adding it everywhere.
- Avoid premature optimization; measure performance and profile before making optimization decisions.
- Use analyzers, formatting, and compiler warnings to maintain quality.
Avoid:
- God classes.
- Giant services.
- Giant Controllers.
- Duplicate code.
- Hidden dependencies.
- Service locator.
- Unnecessary static state.
- Circular dependencies.
- Business logic inside Controllers.
- Business logic inside repositories.
- Database entities leaking into API contracts.
- Direct external-provider calls from Controllers or core business rules.
- Hard-coded configuration, credentials, URLs, constants, or user-facing messages.
- Swallowed exceptions.
- Unbounded retries, concurrency, or memory growth.
- Unnecessary project references and abstractions.

<!-- /source -->

<!-- source:engineering-instructions lines=917-931 -->
# 22. Dependency Injection Standards
- Register all significant services through DI.
- Organize registrations through layer-specific extension methods.
- Keep Program.cs clean and focused on application composition.
- Register module Business Facades and their internal services through the Business project's registration extension.
- Register Data and Integration implementations in their respective registration extensions.
- Wire Business-owned abstractions to Data/Integration implementations at the composition root.
- Do not make Business reference concrete Data or Integration projects merely to register them.
- Choose service lifetimes deliberately: Transient, Scoped, or Singleton according to the service's state, dependencies, and thread-safety.
- Do not inject scoped services into singletons.
- Avoid capturing scoped services in long-lived objects.
- Ensure singleton services are thread-safe and do not retain request-specific state.
- Avoid building nested service providers or resolving dependencies manually from IServiceProvider except in justified framework/composition scenarios.
- Validate DI registrations at startup where supported and useful.

<!-- /source -->

<!-- source:engineering-instructions lines=932-944 -->
# 23. Configuration and Secrets Management
- Use the strongly typed Options Pattern for application and integration configuration.
- Validate important configuration during application startup.
- Support environment-specific configuration.
- Never hard-code credentials or environment-specific URLs.
- Keep configuration separate from business logic.
- Use secure secret providers; use Azure Key Vault and managed identities when deployed to Azure.
- Do not store secrets in ordinary appsettings files committed to source control.
- Define clear configuration ownership and names for each module/provider.
- Fail fast with a clear startup/configuration error when required settings are missing or invalid.
- Do not log secret values when reporting configuration errors.
- Make timeouts, retry limits, cache policies, and provider endpoints configurable where appropriate, with safe defaults and validation.

<!-- /source -->

<!-- source:engineering-instructions lines=945-955 -->
# 24. Documentation Standards
- Every public contract should have meaningful XML documentation where useful.
- Public APIs must have Swagger/OpenAPI documentation.
- Swagger should describe endpoints, parameters, request schemas, response types, error responses, and authentication requirements.
- Keep README and setup instructions accurate.
- Document configuration keys and required environment variables without exposing secret values.
- Document local development, build, test, and deployment steps.
- Record architecture decisions that materially affect the system as Architecture Decision Records (ADRs).
- Document important integration contracts, failure behavior, retry policies, and operational dependencies.
- Keep documentation synchronized with implementation; update it when behavior or contracts change.

<!-- /source -->

# Method Responsibility

Apply Command-Query Separation. A method should have one clear purpose: queries retrieve information, and commands change state.

Avoid methods that unexpectedly retrieve data, modify unrelated state, write data, send notifications, and perform other unrelated operations simultaneously.

Method names must communicate their intent clearly, such as `GetOrderAsync()`, `CalculateOrderAsync()`, `SaveOrderAsync()`, `GetCachedOrderAsync()` and `SetCachedOrderAsync()`.

Avoid ambiguous methods such as `Process()`, `HandleEverything()`, `DoWork()` and `ExecuteStuff()`.
