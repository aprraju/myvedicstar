---
name: dotnet-development
description: Implement or change .NET modules using the Facade-based API, Business, Data, Integration and Shared structure. Use when creating a module, endpoint, service or integration in C#.
---

# .NET Development

Rules: `architecture`, `coding-standards` and `testing-standards` in `.agent-framework/standards/`.

## Place the code

| Code | Project |
|---|---|
| Controller, API-only request or response | `Product.Module.API` |
| Facade interface and class, rules, ports (repository and integration interfaces) | `Product.Module.Business` |
| DbContext, entities, repositories, migrations | `Product.Module.Data` |
| Provider clients, provider models, messaging | `Product.Module.Integration` |
| Contracts, exceptions and enums that cross projects | `Product.Module.Shared` |

Follow the solution's existing spelling of project names (`API` or `Api`).

## Add a capability

1. Add or extend the Facade method. Name it after the use case, and take a `CancellationToken`.
2. Put the rule in an `internal` service. Define any port it needs in Business.
3. Implement the port in Data or Integration. Map entities and provider models before returning.
4. Register each layer in its own extension method, and wire them in the composition root.
5. Add typed, validated options for configuration.
6. Add the thin controller action, with authorization, OpenAPI and Problem Details responses.
7. Test rules through the Facade, then the API path, including refusals and failures.

## Facade visibility

A `public` class cannot take an `internal` type in a public constructor (error CS0051). Keep the interface public and make the implementation internal:

```csharp
public interface ICustomerFacade { Task<CustomerDto> GetAsync(Guid id, CancellationToken ct); }

internal sealed class CustomerFacade(CustomerService service) : ICustomerFacade
{
    public Task<CustomerDto> GetAsync(Guid id, CancellationToken ct) => service.GetAsync(id, ct);
}
```

Register it inside Business: `services.AddScoped<ICustomerFacade, CustomerFacade>();`

## Verify

```sh
dotnet build --nologo
dotnet test --nologo --no-build
node <skills folder>/architecture-compliance/scripts/check-dotnet-boundaries.mjs .
```
