using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using MyVedicStar.Kundali.Business;
using Xunit;

namespace MyVedicStar.Host.Tests.Integration;

/// <summary>The warm-up runs before the first request when it is on, and never keeps the API from starting.</summary>
public sealed class StartupWarmupTests
{
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task Runs_before_the_first_request_only_when_enabled(bool enabled, int expected)
    {
        var warmup = new Warmup(_ => Task.CompletedTask);
        Assert.Equal(HttpStatusCode.OK, await StartAsync(enabled, services => Use(services, warmup)));
        Assert.Equal(expected, warmup.Calls);
    }

    [Fact]
    public async Task A_failing_step_does_not_stop_the_api() =>
        Assert.Equal(HttpStatusCode.OK, await StartAsync(true, services =>
            Use(services, new(_ => throw new InvalidOperationException("no data")))));

    [Fact]
    public async Task A_slow_step_holds_the_start_only_for_the_maximum_wait() =>
        Assert.Equal(HttpStatusCode.OK, await StartAsync(true, services =>
            Use(services, new(token => Task.Delay(Timeout.Infinite, token)))));

    /// <summary>The real sections accept the made-up birth: a section that needs an account would log a failure.</summary>
    [Fact]
    public async Task Every_kundali_section_is_warmed_without_an_account()
    {
        using var logs = new Logs();
        await using var factory = new SharedHostTests.CombinedFactory(persistence: true);
        await using var host = factory.WithWebHostBuilder(builder => builder
            .UseSetting("Astronomy:Provider", "analytical")
            .ConfigureTestServices(services => services.AddSingleton<ILoggerProvider>(logs)));
        await using var scope = host.Services.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<IKundaliWarmup>().RunAsync(CancellationToken.None);

        Assert.DoesNotContain(logs.Messages, message => message.Contains("Kundali section", StringComparison.Ordinal));
    }

    private static void Use(IServiceCollection services, Warmup warmup) =>
        services.Replace(ServiceDescriptor.Scoped<IKundaliWarmup>(_ => warmup));

    private static async Task<HttpStatusCode> StartAsync(bool enabled, Action<IServiceCollection> configure)
    {
        await using var factory = new SharedHostTests.CombinedFactory();
        await using var host = factory.WithWebHostBuilder(builder => builder
            .UseSetting("Warmup:Enabled", enabled.ToString())
            .UseSetting("Warmup:MaximumWait", "00:00:01")
            .ConfigureTestServices(configure));
        using var client = host.CreateClient();
        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative));
        return response.StatusCode;
    }

    private sealed class Warmup(Func<CancellationToken, Task> work) : IKundaliWarmup
    {
        public int Calls { get; private set; }

        public Task RunAsync(CancellationToken token)
        {
            Calls++;
            return work(token);
        }
    }

    private sealed class Logs : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Messages { get; } = new();
        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Messages.Enqueue(formatter(state, exception));
        public void Dispose() { }
    }
}
