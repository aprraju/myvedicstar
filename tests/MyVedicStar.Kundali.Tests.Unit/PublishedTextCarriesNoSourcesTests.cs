using System.Text.Json;
using System.Text.RegularExpressions;
using MyVedicStar.API.Contracts;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Calculation;
using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// Owner decision: "I do not want any cited sources". The text Star publishes - in a section response or in the
/// Kundali PDF - states the rule or the content only; it never names a book, author, translator, chapter, verse or
/// page. Provenance stays in code comments and engineering docs.
/// </summary>
public sealed partial class PublishedTextCarriesNoSourcesTests
{
    private static readonly JsonSerializerOptions ApiJson = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    [GeneratedRegex(@"BPHS|Raman|Meeus|Santhanam|K\.\s?N\.\s?Rao|Brihat|Jataka|Saravali|Upadesa|Sutras?\b|\bch\.\s?\d|"
        + @"sloka|verse|chapter|folio|translat|cited|citation|\bsource\b|\d+\.\d+-\d+", RegexOptions.IgnoreCase)]
    private static partial Regex Citation();

    private static void AssertNoCitation(string? text, string where) =>
        Assert.False(text is not null && Citation().IsMatch(text), $"{where} names a source: \"{text}\"");

    [Fact]
    public void The_Jaimini_and_upagraha_rule_statements_name_no_source()
    {
        AssertNoCitation(KundaliSpecialPointsConventions.PadaRules, "padaRules");
        AssertNoCitation(KundaliSpecialPointsConventions.UpagrahaRules, "upagrahas.rules");
    }

    [Fact]
    public void The_Sthira_karaka_notes_name_no_source()
    {
        foreach (var karaka in JaiminiKarakas.Sthira) AssertNoCitation(karaka.Note, $"sthira[{karaka.Graha}].note");
    }

    [Fact]
    public void The_capability_notes_name_no_source()
    {
        foreach (var note in KundaliCapabilities.Report().UnsupportedCapabilities) AssertNoCitation(note, "capabilities");
    }

    [Fact]
    public void The_published_rule_versions_name_no_source()
    {
        foreach (var version in new[]
        {
            Ashtakavarga.RulesVersion, BhavaChalit.RulesVersion, BhavaChalit.DrishtiRulesVersion,
            JaiminiKarakas.RulesVersion, GrahaAvasthas.RulesVersion, Avakhada.RulesVersion, Gochar.RulesVersion,
            GrahaFriendship.RulesVersion,
        })
        {
            Assert.DoesNotMatch(@"(?i)bphs|raman", version);
        }
    }

    [Fact]
    public void The_Ashtakavarga_legend_note_states_the_threshold_only()
    {
        var sarva = Enumerable.Repeat(28, 12).ToArray();
        var bhinna = Ashtakavarga.ScoredPlanets.ToDictionary(planet => planet,
            _ => (IReadOnlyList<int>)Enumerable.Repeat(4, 12).ToArray());
        var section = new KundaliAshtakavargaSection(Ashtakavarga.RulesVersion, bhinna, sarva,
            new KundaliAshtakavargaTotals(bhinna.ToDictionary(pair => pair.Key, _ => 48), 336), [],
            StrongThreshold: 28);

        var json = JsonSerializer.Serialize(KundaliAshtakavargaResponse.From(section), ApiJson);

        Assert.Contains("A sign with 28 or more Sarvashtakavarga bindus is strong; fewer is weak.", json);
        AssertNoCitation(json, "ashtakavarga");
    }

    [Fact]
    public void The_report_prints_remedies_without_a_source_column()
    {
        var remedies = new KundaliRemediesSection(RemedyCatalogue.Version,
            [new KundaliRemedy("yoga:example", "evaluated", "general", "A suggestion.", "A tradition", "A book, p. 12")],
            []);

        var chapter = KundaliReportComposer.Yogas(null, remedies);

        var table = Assert.Single(Assert.IsType<KundaliReportChapter>(chapter).Blocks.OfType<KundaliReportTable>());
        Assert.Equal(["For", "Kind", "Suggestion"], table.Header);
        Assert.DoesNotContain(table.Rows.SelectMany(row => row), cell => cell.Contains("A book", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(JaiminiKarakas.SevenKarakaScheme, "Chara karakas (seven karakas)")]
    [InlineData(JaiminiKarakas.EightKarakaScheme, "Chara karakas (eight karakas, with Rahu)")]
    public void The_report_names_the_karaka_scheme_by_its_count(string scheme, string heading)
    {
        var karakas = new KundaliKarakasSection(JaiminiKarakas.RulesVersion, scheme,
            [JaiminiKarakas.SevenKarakaScheme, JaiminiKarakas.EightKarakaScheme],
            [new KundaliCharaKaraka("atma", "Sun", 29.5, false)], [], []);

        var chapter = KundaliReportComposer.Jaimini(karakas, null, null);

        Assert.Contains(Assert.IsType<KundaliReportChapter>(chapter).Blocks.OfType<KundaliReportSubheading>(),
            block => block.Text == heading);
    }
}
