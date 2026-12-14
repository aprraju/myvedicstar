using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace MyVedicDay.Api.Infrastructure.OpenApi;

internal sealed class ApiDocumentTransformer(IConfiguration configuration) : IOpenApiDocumentTransformer
{
    internal const string Title = "MyVedicStar API";

    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        document.Info = new OpenApiInfo
        {
            Title = ApiDocumentTransformer.Title,
            Version = "v1",
            Description = "MyVedicStar account, profile, Kundali and location services.",
        };

        // A single BearerAuth scheme makes Swagger UI show one "Authorize" dialog that reliably
        // injects Authorization: Bearer <token> on every secured request.  Runtime validation is
        // multi-provider (Google, Entra, Apple, Facebook) — the scheme name is a Swagger hint only.
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[SecurityOperationTransformer.BearerSchemeId] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "JWT Bearer token from any supported identity provider: Google, Azure Entra External ID, Apple, or Facebook.",
        };

        foreach (var provider in SecurityOperationTransformer.EnabledProviders(configuration))
        {
            document.Components.SecuritySchemes[provider] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = provider == "Facebook" ? "JWT or opaque access token" : "JWT",
                Description = $"Bearer token from {provider}.",
            };
        }

        return Task.CompletedTask;
    }
}
