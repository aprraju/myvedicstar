using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Astronomy.Core;
using MyVedicStar.Kundali.Calculation;
using NodaTime;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// The transit search was made adaptive (sign-edge-aware skipping on the same day grid, and a bisection whose midpoints
/// are mostly answered from a pinned crossing) because the section took 1-2 s on a warm instance. These tests hold the
/// two promises that change made: the answers are IDENTICAL to the old day-by-day walk, and the ephemeris is asked far
/// fewer times.
/// </summary>
/// <remarks>
/// Run against the real analytical ephemeris and ayanamsa, not a stub: the speed-up depends on real Saturn and Jupiter
/// motion (stations, retrograde re-crossings), and identity has to hold on exactly those cases. The reference instants
/// are chosen to straddle real retrograde re-crossings: Jupiter Gemini/Cancer in 2025-26, Saturn Aquarius/Pisces in
/// 2025, and Saturn's 2009-2011 Virgo/Libra back-and-forth.
/// </remarks>
public sealed class TransitSearchEquivalenceTests(Xunit.Abstractions.ITestOutputHelper output)
{
    public static TheoryData<string, double> Charts => new()
    {
        { "2026-12-22T10:00:00Z", 100.0 },   // Cancer Moon: Sade Sati in the future
        { "2025-06-01T00:00:00Z", 335.0 },   // Pisces Moon: Saturn retrograde re-crossing into Aquarius
        { "2010-03-15T06:30:00Z", 190.0 },   // Libra Moon: Saturn's Virgo/Libra oscillation
        { "1999-08-11T11:00:00Z", 15.0 },    // Aries Moon
        { "2040-01-01T00:00:00Z", 255.0 },   // Sagittarius Moon
    };

    [Theory]
    [MemberData(nameof(Charts))]
    public void The_adaptive_search_returns_exactly_what_the_day_by_day_walk_returned(string at, double moon)
    {
        using var provider = new ServiceCollection().AddAstronomy().BuildServiceProvider();
        var grahas = provider.GetRequiredService<IGrahaPositionsProvider>();
        var ayanamsa = provider.GetRequiredService<IAyanamsa>();
        var instant = Instant.FromDateTimeOffset(DateTimeOffset.Parse(at, System.Globalization.CultureInfo.InvariantCulture));

        var legacy = new LegacyTransitCalculator(grahas, ayanamsa);
        var current = new TransitCalculator(grahas, ayanamsa);

        foreach (var graha in new[] { "Saturn", "Jupiter" })
        {
            Assert.Equal(legacy.WindowsAround(graha, instant, 730), current.WindowsAround(graha, instant, 730));
        }

        var oldSadeSati = legacy.SadeSati(moon, instant);
        var newSadeSati = current.SadeSati(moon, instant);
        Assert.Equal(oldSadeSati is null, newSadeSati is null);
        if (oldSadeSati is not null && newSadeSati is not null)
        {
            Assert.Equal(oldSadeSati with { Phases = [] }, newSadeSati with { Phases = [] });
            Assert.Equal(oldSadeSati.Phases, newSadeSati.Phases);
        }

        // And with the production call order - Sade Sati AFTER the ingress lists - the remembered boundaries change
        // nothing either.
        var reused = new TransitCalculator(grahas, ayanamsa);
        Assert.Equal(legacy.WindowsAround("Saturn", instant, 730), reused.WindowsAround("Saturn", instant, 730));
        var reusedSadeSati = reused.SadeSati(moon, instant);
        Assert.Equal(oldSadeSati?.Phases ?? [], reusedSadeSati?.Phases ?? []);
    }

    [Fact]
    public void A_whole_transit_section_asks_the_ephemeris_a_bounded_number_of_times()
    {
        using var provider = new ServiceCollection().AddAstronomy().BuildServiceProvider();
        var ayanamsa = provider.GetRequiredService<IAyanamsa>();
        var legacyCount = new CountingGrahas(provider.GetRequiredService<IGrahaPositionsProvider>());
        var currentCount = new CountingGrahas(provider.GetRequiredService<IGrahaPositionsProvider>());
        var instant = Instant.FromUtc(2026, 12, 22, 10, 0);

        Section(new LegacyTransitCalculatorAdapter(new LegacyTransitCalculator(legacyCount, ayanamsa)), instant);
        Section(new TransitCalculatorAdapter(new TransitCalculator(currentCount, ayanamsa)), instant);

        // The day-by-day walk made ~15,000 calls (one per day over 34 years of Saturn, plus both ingress lists and
        // 17 bisection steps per boundary). The bound is an absolute budget, not a ratio, so a regression that
        // quietly reintroduces a daily walk fails here however the legacy count moves.
        output.WriteLine($"ephemeris calls: legacy {legacyCount.Calls}, adaptive {currentCount.Calls}");
        Assert.True(legacyCount.Calls > 10_000, $"legacy walk made {legacyCount.Calls} calls");
        Assert.True(currentCount.Calls <= 800,
            $"the adaptive search made {currentCount.Calls} ephemeris calls; budget is 800 (legacy {legacyCount.Calls}).");
    }

    [Fact]
    public void A_whole_transit_section_is_computed_well_inside_the_latency_budget()
    {
        using var provider = new ServiceCollection().AddAstronomy().BuildServiceProvider();
        var grahas = provider.GetRequiredService<IGrahaPositionsProvider>();
        var ayanamsa = provider.GetRequiredService<IAyanamsa>();
        var instant = Instant.FromUtc(2026, 12, 22, 10, 0);

        // Warm the JIT on a different instant so the measurement is the algorithm, not first-call compilation.
        Section(new TransitCalculatorAdapter(new TransitCalculator(grahas, ayanamsa)), instant - Duration.FromDays(400));

        var best = long.MaxValue;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var watch = Stopwatch.StartNew();
            Section(new TransitCalculatorAdapter(new TransitCalculator(grahas, ayanamsa)), instant);
            best = Math.Min(best, watch.ElapsedMilliseconds);
        }

        output.WriteLine($"transit section: {best} ms (best of three)");

        // Production budget is 150 ms server time; the guard is deliberately looser (best of three, 600 ms) so a loaded
        // CI runner does not fail it, while the old walk (1-2 s) still would.
        Assert.True(best < 600, $"transit section took {best} ms (best of three).");
    }

    private static void Section(ITransitSearch calculator, Instant instant)
    {
        calculator.Windows("Saturn", instant);
        calculator.Windows("Jupiter", instant);
        calculator.SadeSati(100.0, instant);
    }

    private interface ITransitSearch
    {
        void Windows(string graha, Instant instant);
        void SadeSati(double moon, Instant instant);
    }

    private sealed class TransitCalculatorAdapter(TransitCalculator calculator) : ITransitSearch
    {
        public void Windows(string graha, Instant instant) => calculator.WindowsAround(graha, instant, 730);
        public void SadeSati(double moon, Instant instant) => calculator.SadeSati(moon, instant);
    }

    private sealed class LegacyTransitCalculatorAdapter(LegacyTransitCalculator calculator) : ITransitSearch
    {
        public void Windows(string graha, Instant instant) => calculator.WindowsAround(graha, instant, 730);
        public void SadeSati(double moon, Instant instant) => calculator.SadeSati(moon, instant);
    }

    private sealed class CountingGrahas(IGrahaPositionsProvider inner) : IGrahaPositionsProvider
    {
        public int Calls { get; private set; }

        public GrahaSupport GetSupport() => inner.GetSupport();

        public IReadOnlyList<GrahaPosition> GetSiderealPositions(double julianDayUt, double ayanamsaDegrees)
        {
            Calls++;
            return inner.GetSiderealPositions(julianDayUt, ayanamsaDegrees);
        }
    }
}
