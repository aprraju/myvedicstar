using System.IO.Compression;
using Microsoft.AspNetCore.ResponseCompression;

namespace MyVedicStar.API.Hosting;

/// <summary>
/// Brotli/gzip compression of API responses. JSON compresses roughly 4-9x, which matters more than server time for
/// the browser: every response crosses APIM and the public internet.
/// </summary>
/// <remarks>
/// Compression is applied to HTTPS because TLS terminates in front of the API. BREACH needs a secret the browser
/// attaches automatically (a cookie) plus attacker-reflected input in the same response; this API authenticates with
/// a bearer header that a cross-site page cannot make the browser send, and it returns no secrets or tokens.
/// Disable with <c>ResponseCompression:Enabled=false</c>.
/// </remarks>
public static class ApiResponseCompression
{
    /// <summary>Configuration key that turns compression off (it is on by default).</summary>
    public const string EnabledKey = "ResponseCompression:Enabled";

    /// <summary>Registers Brotli and gzip at their fastest levels for JSON and problem details.</summary>
    public static IServiceCollection AddApiResponseCompression(this IServiceCollection services, IConfiguration configuration)
    {
        if (!configuration.GetValue(EnabledKey, true)) return services;
        services.AddResponseCompression(options =>
        {
            options.EnableForHttps = true;
            options.Providers.Add<BrotliCompressionProvider>();
            options.Providers.Add<GzipCompressionProvider>();
            options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(["application/problem+json"]);
        });
        services.Configure<BrotliCompressionProviderOptions>(options => options.Level = CompressionLevel.Fastest);
        services.Configure<GzipCompressionProviderOptions>(options => options.Level = CompressionLevel.Fastest);
        return services;
    }

    /// <summary>Adds the compression middleware; call first so every later middleware's response is compressed.</summary>
    public static WebApplication UseApiResponseCompression(this WebApplication app)
    {
        if (app.Configuration.GetValue(EnabledKey, true)) app.UseResponseCompression();
        return app;
    }
}
