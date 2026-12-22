using MyVedicStar.Kundali.Calculation;
using NodaTime;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>Vimshottari to four levels, Yogini and Chara to two, and the balance-at-birth rule (synthetic chart).</summary>
public sealed class DashaDrillDownTests
{
    private static readonly Instant Birth = Instant.FromUtc(1990, 4, 12, 6, 45);

    // 87.3 degrees: Punarvasu (Jupiter), 0.55 of the nakshatra elapsed - a balance of the Jupiter mahadasha at birth.
    private static IReadOnlyList<DashaNode> Roots() =>
        DashaDrillDown.VimshottariRoots(VimshottariDasha.BuildMahadashas(87.3, Birth));

    [Fact]
    public void The_balance_mahadasha_keeps_its_full_term_start()
    {
        var first = Roots()[0];
        Assert.Equal("Jupiter", first.Lord);
        Assert.Equal(Birth, first.Start);
        Assert.Equal(16.0 * VimshottariDasha.DaysPerDashaYear, (first.End - first.FullStart).TotalDays, 6);
    }

    [Fact]
    public void Antardashas_of_the_balance_are_those_of_the_full_term_cut_at_birth()
    {
        var first = Roots()[0];
        var antaras = DashaDrillDown.VimshottariChildren(first);
        var full = VimshottariSubPeriods.Build("Jupiter", first.FullStart, first.End);

        // Elapsed antardashas are dropped; the one running at birth starts at birth; the rest are the full term's own.
        var running = full.First(sub => sub.EndUtc > Birth);
        Assert.Equal(running.Lord, antaras[0].Lord);
        Assert.Equal(Birth, antaras[0].Start);
        Assert.Equal(running.EndUtc, antaras[0].End);
        Assert.Equal(full.SkipWhile(sub => sub.EndUtc <= Birth).Select(sub => sub.Lord), antaras.Select(a => a.Lord));
        Assert.True(antaras.Count < 9);
    }

    [Fact]
    public void A_full_mahadasha_opens_to_nine_contiguous_levels_down_to_sookshma()
    {
        var node = Roots()[2];
        for (var level = 2; level <= DashaDrillDown.VimshottariLevels; level++)
        {
            var children = DashaDrillDown.VimshottariChildren(node);
            Assert.Equal(9, children.Count);
            Assert.Equal(node.Lord, children[0].Lord);
            Assert.Equal(node.Start, children[0].Start);
            Assert.Equal(node.End, children[^1].End);
            for (var i = 1; i < children.Count; i++)
                Assert.Equal(children[i - 1].End, children[i].Start);
            node = children[3];
        }
    }

    [Fact]
    public void Resolve_follows_indices_and_refuses_paths_past_the_deepest_level()
    {
        var resolved = DashaDrillDown.Resolve(Roots(), [2, 1, 0], DashaDrillDown.VimshottariChildren, 4);
        Assert.NotNull(resolved);
        Assert.Equal(3, resolved.Value.Chain.Count);
        Assert.Equal(9, resolved.Value.Children.Count);

        Assert.Null(DashaDrillDown.Resolve(Roots(), [2, 1, 0, 0], DashaDrillDown.VimshottariChildren, 4));
        Assert.Null(DashaDrillDown.Resolve(Roots(), [99], DashaDrillDown.VimshottariChildren, 4));
    }

    [Fact]
    public void Yogini_antardashas_start_with_the_dasha_and_split_it_over_36_years()
    {
        var periods = YoginiDasha.BuildLifetime(87.3, Birth);
        var full = DashaDrillDown.YoginiRoots(periods)[1];
        var antaras = DashaDrillDown.YoginiChildren(full);

        Assert.Equal(8, antaras.Count);
        Assert.Equal(full.Lord, antaras[0].Lord);
        Assert.Equal(full.End, antaras[^1].End);
        var parentDays = (full.End - full.Start).TotalDays;
        Assert.Equal(parentDays * YoginiDasha.YearsOf(antaras[1].Lord) / 36.0,
            (antaras[1].End - antaras[1].Start).TotalDays, 6);
    }

    [Fact]
    public void Chara_antardashas_are_twelve_equal_parts()
    {
        var mahadasha = new CharaPeriod("Aries", Birth, Birth + Duration.FromDays(3652.5), 10);
        var antaras = DashaDrillDown.CharaChildren(DashaDrillDown.CharaRoots([mahadasha])[0]);
        Assert.Equal(12, antaras.Count);
        Assert.Equal(mahadasha.EndUtc, antaras[^1].End);
    }

    [Fact]
    public void The_current_path_contains_the_instant_at_every_level()
    {
        var at = Birth + Duration.FromDays(20_000);
        var path = DashaDrillDown.PathAt(Roots(), at, DashaDrillDown.VimshottariChildren, 4);
        Assert.Equal(4, path.Count);
        Assert.All(path, node => Assert.True(at >= node.Start && at < node.End));
    }
}
