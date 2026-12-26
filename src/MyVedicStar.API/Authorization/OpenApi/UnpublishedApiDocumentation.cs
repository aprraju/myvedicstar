using Microsoft.Extensions.Options;
using MyVedicStar.API.Authorization.Options;

namespace MyVedicStar.API.Hosting;

internal static class UnpublishedApiDocumentation
{
    /// <summary>Answers 404 for the OpenAPI document and Swagger UI unless <c>ApiDocumentation:Published</c> is on.</summary>
    internal static IApplicationBuilder UseUnpublishedApiDocumentation(this WebApplication app)
    {
        var options = app.Services.GetRequiredService<IOptions<ApiDocumentationOptions>>().Value;
        if (options.Published) return app;

        PathString[] hidden = ["/openapi", "/" + options.SwaggerUiRoutePrefix];
        return app.Use((context, next) =>
        {
            if (!hidden.Any(path => context.Request.Path.StartsWithSegments(path))) return next(context);
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        });
    }
}
