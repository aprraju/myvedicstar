using System.Security.Cryptography;
using System.Text;

namespace MyVedicStar.API.Hosting;

/// <summary>What happens to a request that did not come through the API gateway.</summary>
public enum GatewayCheckMode
{
    /// <summary>It is served, as on a local or test host.</summary>
    Off,

    /// <summary>It is served and reported in the log.</summary>
    Report,

    /// <summary>It is answered with 403.</summary>
    Enforce,
}

/// <summary>
/// The container also has a public address of its own, where the gateway's sign-in check and limits do not apply. The
/// gateway therefore adds a secret header to every request it forwards, replacing any value the client sent, and this
/// check looks for it. Health checks are exempt: the platform and the deployment call them directly.
/// </summary>
/// <remarks>
/// Settings: <c>Security:GatewayCheck</c> (<see cref="GatewayCheckMode"/>), <c>Security:OriginVerifyHeader</c> and the
/// Key Vault secret <c>Security:OriginVerifySecret</c>. Turn on <see cref="GatewayCheckMode.Report"/> first: if the two
/// sides ever held different values, <see cref="GatewayCheckMode.Enforce"/> would refuse everyone.
/// </remarks>
public static class GatewayOnly
{
    private static readonly TimeSpan ReportEvery = TimeSpan.FromMinutes(1);

    /// <summary>Adds the check; call first, so that nothing else runs for a refused request.</summary>
    public static WebApplication UseGatewayOnly(this WebApplication app)
    {
        var mode = app.Configuration.GetValue("Security:GatewayCheck", GatewayCheckMode.Off);
        if (mode == GatewayCheckMode.Off) return app;

        var secret = app.Configuration["Security:OriginVerifySecret"];
        if (string.IsNullOrWhiteSpace(secret))
            throw new InvalidOperationException("Security:GatewayCheck needs the secret Security:OriginVerifySecret.");
        // Hashes have one length, so the comparison takes the same time for every value.
        var expected = Hash(secret);
        var header = app.Configuration["Security:OriginVerifyHeader"] ?? "X-Origin-Verify";
        PathString[] open =
        [
            app.Configuration["HealthChecks:LivenessPath"] ?? "/health/live",
            app.Configuration["HealthChecks:ReadinessPath"] ?? "/health/ready",
        ];
        var time = app.Services.GetRequiredService<TimeProvider>();
        var unreported = 0;
        var lastReport = long.MinValue;

        app.Use((context, next) =>
        {
            var sent = context.Request.Headers[header];
            // Removed, so that the secret cannot reach a log or another service.
            context.Request.Headers.Remove(header);
            if (sent.Count == 1 && CryptographicOperations.FixedTimeEquals(Hash(sent[0]!), expected)
                || open.Contains(context.Request.Path))
                return next(context);

            // At most one line a minute: anyone can send these requests, and every line costs storage.
            var count = Interlocked.Increment(ref unreported);
            var previous = Interlocked.Read(ref lastReport);
            var now = time.GetTimestamp();
            if ((previous == long.MinValue || time.GetElapsedTime(previous, now) >= ReportEvery)
                && Interlocked.CompareExchange(ref lastReport, now, previous) == previous)
            {
                Interlocked.Add(ref unreported, -count);
                app.Logger.LogWarning(
                    "{Count} request(s) did not come through the gateway ({Mode}), the last one {Method} {Path}, with the header: {HeaderSent}.",
                    count, mode, context.Request.Method, context.Request.Path, sent.Count > 0);
            }

            if (mode != GatewayCheckMode.Enforce) return next(context);
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        });
        return app;
    }

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));
}
