using System.Globalization;
using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Business;

/// <summary>
/// Turns the Kundali section records into report chapters that read like the Kundali pages of the web app: the same
/// titles, tables, column names, sentences and charts. Pure: it formats what the section reads returned and derives
/// nothing beyond what the pages derive for display.
/// </summary>
/// <remarks>
/// <para><b>Wording</b> follows the web catalogue (<c>packages/localization/src/catalogs/en.ts</c>, <c>kundali.*</c>). A
/// value that could not be produced is explained with the page's own sentence for it, never with an internal field name
/// or reason code.</para>
/// </remarks>
internal static class KundaliReportComposer
{
    private const string None = "\u2014";
    private const string NotAvailable = "Not available";
    private const double VirupasPerRupa = 60d;

    private static readonly string[] SignShort =
        ["Ari", "Tau", "Gem", "Can", "Leo", "Vir", "Lib", "Sco", "Sag", "Cap", "Aqu", "Pis"];

    private static readonly string[] GrahaOrder =
        ["Sun", "Moon", "Mars", "Mercury", "Jupiter", "Venus", "Saturn", "Rahu", "Ketu"];

    private static readonly IReadOnlyDictionary<string, string> GrahaShort =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Sun"] = "Su", ["Moon"] = "Mo", ["Mars"] = "Ma", ["Mercury"] = "Me", ["Jupiter"] = "Ju",
            ["Venus"] = "Ve", ["Saturn"] = "Sa", ["Rahu"] = "Ra", ["Ketu"] = "Ke",
        };

    // ------------------------------------------------------------------------------------------- birth details

    /// <summary>Birth details, the Panchang at birth, the astrological overview and the Avakhada chakra.</summary>
    public static IEnumerable<KundaliReportChapter> Overview(KundaliOverview? overview,
        KundaliBasicDetailsSection? basic, KundaliAvakhadaSection? avakhada)
    {
        var tz = overview?.BirthDetails.TimezoneId ?? basic?.Birth.TimezoneId;
        var birth = new List<KundaliReportBlock>();
        if (overview is not null)
        {
            var b = overview.BirthDetails;
            birth.Add(new KundaliReportFacts(Present(
                Fact("Name", b.Name),
                Fact("Date of birth", b.BirthDate.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)),
                Fact("Time of birth", BirthTime(b)),
                Fact("Place of birth", b.PlaceName),
                Fact("Latitude", Coordinate(b.Latitude, "N", "S")),
                Fact("Longitude", Coordinate(b.Longitude, "E", "W")),
                Fact("Time zone", b.TimezoneId))));
        }

        if (basic is not null) birth.AddRange(BasicDetails(basic, tz));
        if (birth.Count > 0) yield return new KundaliReportChapter("Birth details", birth);
        if (overview is not null) yield return AstrologicalOverview(overview, tz);
        if (avakhada is not null && AvakhadaChakra(avakhada) is { } chakra) yield return chakra;
    }

    private static IEnumerable<KundaliReportBlock> BasicDetails(KundaliBasicDetailsSection basic, string? tz)
    {
        yield return new KundaliReportSubheading("Birth data");
        yield return new KundaliReportFacts([
            Stated("Weekday", basic.Birth.CivilWeekday),
            Stated("Zone offset", basic.Birth.ZoneOffsetMinutes is { } offset ? Offset(offset) : null),
            Stated("Local time correction", basic.Birth.LocalMeanTimeCorrectionMinutes is { } correction
                ? SignedMinutes(correction) : null),
            Stated("LMT at birth", basic.Birth.LocalMeanTime?.ToString("MMM d, yyyy, HH:mm:ss",
                CultureInfo.InvariantCulture)),
            Stated("UTC at birth", basic.Birth.Utc?.UtcDateTime.ToString("MMM d, yyyy, HH:mm:ss",
                CultureInfo.InvariantCulture)),
        ]);

        yield return new KundaliReportSubheading("Birth Panchang");
        if (basic.Panchang is { } p)
        {
            yield return new KundaliReportFacts([
                Stated("Tithi", p.Tithi),
                Stated("Paksha", p.Paksha),
                Stated("Yoga", p.Yoga),
                Stated("Karana", p.Karana),
                Stated("Hindu weekday", p.Vara),
                Stated("Sunrise", Time(p.Sunrise, tz)),
                Stated("Sunset", Time(p.Sunset, tz)),
                Stated("Day duration", p.DayDurationMinutes is { } day ? Duration(day) : null),
                Stated("Ishtkaal", p.IshtkaalGhati is { } ghati
                    ? string.Create(CultureInfo.InvariantCulture, $"{ghati} ghati {p.IshtkaalPala ?? 0} pala")
                    : null),
            ]);
            if (basic.Unsupported.Any(gap => gap.Reason == "no-sunrise"))
                yield return new KundaliReportParagraph("The Sun does not rise or set here on this day, so "
                    + "sunrise-based values do not exist.", Muted: true);
        }

        else
        {
            yield return Withheld(basic.Unsupported, "Panchang");
        }

        yield return new KundaliReportSubheading("Astronomical data");
        if (basic.Astronomy is { } a)
        {
            yield return new KundaliReportFacts([
                Stated("Ayanamsa", $"{Ayanamsa(a.Ayanamsa)} {Dms(a.AyanamsaDegrees)}"),
                Stated("Julian day", a.JulianDayUt.ToString("0.00000", CultureInfo.InvariantCulture)),
                Stated("Obliquity", Dms(a.TrueObliquityDegrees)),
                Stated("Sidereal time", Hms(a.LocalSiderealTimeDegrees)),
            ]);
        }
        else
        {
            yield return Withheld(basic.Unsupported, "Astronomy");
        }
    }

    /// <summary>Stands where a withheld part would be and says why it is missing, as the page does.</summary>
    private static KundaliReportParagraph Withheld(IReadOnlyList<KundaliUnsupportedField> unsupported, string path) =>
        new("Not available: " + FieldReason(unsupported.FirstOrDefault(gap => gap.Path == path)?.Reason
            ?? KundaliUnsupportedReasons.EngineUnavailable) + ".", Muted: true);

    private static KundaliReportChapter AstrologicalOverview(KundaliOverview overview, string? tz)
    {
        var conventions = overview.Conventions;
        return new KundaliReportChapter("Astrological overview",
        [
            new KundaliReportFacts([
                Stated("Ascendant (Lagna)", overview.Ascendant is { } asc
                    ? $"{asc.Sign}, {DegreeInSign((double)asc.DegreeWithinSign)} \u2014 {asc.Nakshatra}"
                    : null),
                Stated("Moon sign", overview.MoonSign),
                Stated("Sun sign", overview.SunSign),
                Stated("Current dasha", overview.CurrentDasha is { } dasha
                    ? $"{dasha.Lord} {DashaLevel(dasha.Level)}, until {Date(dasha.EndUtc, tz)}"
                    : null),
            ]),
            new KundaliReportParagraph($"Calculated with {Ephemeris(conventions)}, {Ayanamsa(conventions.Ayanamsa)} "
                + $"ayanamsa, {HouseSystem(conventions.HouseSystem)} houses.", Muted: true),
        ]);
    }

    private static KundaliReportChapter? AvakhadaChakra(KundaliAvakhadaSection avakhada)
    {
        var blocks = new List<KundaliReportBlock>();
        if (avakhada.Avakhada is { } v)
        {
            blocks.Add(new KundaliReportParagraph("Birth identity from the Moon sign and nakshatra."));
            blocks.Add(new KundaliReportFacts(Present(
                Fact("Varna", v.Varna), Fact("Vashya", v.Vashya), Fact("Yoni", v.Yoni), Fact("Gana", v.Gana),
                Fact("Nadi", v.Nadi), Fact("Tatva", v.Tatva), Fact("Rashi", v.MoonSign),
                Fact("Rashi lord", v.MoonSignLord),
                Fact("Nakshatra-Pada", $"{v.Nakshatra}, pada {Int(v.NakshatraPada)}"),
                Fact("Nakshatra lord", v.NakshatraLord), Fact("Lagna", v.Lagna), Fact("Lagna lord", v.LagnaLord),
                Fact("Sun sign (Indian)", v.SunSignSidereal), Fact("Sun sign (Western)", v.SunSignTropical),
                Fact("Paya", v.Paya?.Value), Fact("Paya (nakshatra based)", v.PayaByNakshatra.Value),
                Fact("Yunja", v.Yunja.Value),
                // The page adds the Devanagari letter, which the standard PDF fonts cannot print.
                Fact("Name alphabet", v.Namakshar.Syllable))));
            var f = v.FavourablePoints;
            blocks.Add(new KundaliReportSubheading("Favourable points"));
            blocks.Add(new KundaliReportFacts(Present(
                Fact("Lucky day", f.Weekday), Fact("Lucky number", Int(f.Number)), Fact("Lucky colour", f.Colour),
                Fact("Lucky stone", f.Gem), Fact("Lucky direction", f.Direction), Fact("Deity", f.Deity))));
            var g = v.Ghatak;
            blocks.Add(new KundaliReportSubheading("Ghatak chakra"));
            blocks.Add(new KundaliReportFacts(Present(
                Fact("Month", g.Month), Fact("Tithi", $"{g.TithiGroup} ({Numbers(g.Tithis)})"),
                Fact("Weekday", g.Weekday), Fact("Nakshatra", g.Nakshatra), Fact("Yoga", g.Yoga),
                Fact("Karana", g.Karana), Fact("Prahar", Int(g.Prahar)),
                Fact("Moon sign (male)", g.MoonSignMale), Fact("Moon sign (female)", g.MoonSignFemale),
                Fact("Lagna (same sex)", g.LagnaSameSex), Fact("Lagna (opposite sex)", g.LagnaOppositeSex))));
        }

        if (avakhada.Unsupported.Count > 0)
        {
            blocks.Add(new KundaliReportSubheading("Not shown"));
            blocks.AddRange(avakhada.Unsupported.Select(gap => new KundaliReportParagraph(
                $"{Humanize(gap.Path)}: {DetailsReason(gap.Reason)}")).Distinct());
        }

        return blocks.Count == 0 ? null : new KundaliReportChapter("Avakhada chakra", blocks);
    }

    // ------------------------------------------------------------------------------------------------- charts

    /// <summary>
    /// The Lagna chart (with degrees), the Navamsa and the Moon chart: the same birth chart counted from the Moon.
    /// Retrograde and combust grahas are marked from <paramref name="planets"/>.
    /// </summary>
    public static KundaliReportChapter? MainCharts(IReadOnlyList<KundaliChartsSection> charts,
        KundaliPlanetsSection? planets)
    {
        if (charts.Count == 0) return null;
        var blocks = new List<KundaliReportBlock>();
        var drawn = new List<KundaliReportChart>();
        foreach (var chart in charts)
        {
            var title = chart.Divisional switch
            {
                1 => "Lagna chart (D1)", 9 => "Navamsa (D9)", _ => $"D{Int(chart.Divisional)} {chart.Method}"
            };
            // A placement carries its natal degree, which is only the degree in the Rashi chart itself.
            AddChart(drawn, blocks, title, chart, degrees: chart.Divisional == 1, planets);
        }

        if (charts.FirstOrDefault(chart => chart.Divisional == 1) is { } rashi && Drawable(rashi))
        {
            var moon = rashi.Houses.SelectMany(house => house.Placements)
                .FirstOrDefault(placement => placement.Planet == "Moon")?.Sign;
            if (moon is null)
                blocks.Add(new KundaliReportParagraph(
                    "The Moon\u2019s position was not calculated, so the Chandra chart cannot be drawn."));
            else
                drawn.Add(new KundaliReportChart("Moon chart", Labels(rashi.Houses, planets: planets), moon)
                {
                    Caption = $"Moon in {moon}; houses are counted from it.", Marker = "Moon"
                });
        }

        if (drawn.Count > 0) blocks.Insert(0, new KundaliReportCharts(drawn));
        if (planets is not null && drawn.Count > 0)
            blocks.Insert(1, new KundaliReportParagraph("R retrograde, C combust.", Muted: true));
        return new KundaliReportChapter("Birth charts", blocks);
    }

    /// <summary>Every divisional chart: a sign table for the Lagna and all planets, then each chart drawn.</summary>
    public static KundaliReportChapter? Divisional(KundaliVargasSection? vargas)
    {
        if (vargas is null || vargas.Vargas.Count == 0) return null;
        var planets = InOrder(vargas.Vargas.SelectMany(varga => varga.Houses.SelectMany(house => house.Placements))
            .Select(placement => placement.Planet));
        var header = new List<string> { "Planet" };
        header.AddRange(vargas.Vargas.Select(varga => "D" + Int(varga.Divisional)));
        var rows = new List<IReadOnlyList<string>>
        {
            new[] { "Lagna" }.Concat(vargas.Vargas.Select(varga => ShortSign(varga.AscendantSign))).ToArray()
        };
        rows.AddRange(planets.Select(planet => new[] { planet }.Concat(vargas.Vargas.Select(varga =>
            ShortSign(varga.Houses.SelectMany(house => house.Placements)
                .FirstOrDefault(placement => placement.Planet == planet)?.Sign))).ToArray()));

        var widths = new List<float> { 2f };
        widths.AddRange(vargas.Vargas.Select(_ => 1f));
        var notes = new List<KundaliReportBlock>();
        var charts = new List<KundaliReportChart>();
        // One missing birth time withholds every chart for the same reason; it is said once, not sixteen times.
        if (vargas.Vargas.Count > 1 && !vargas.Vargas.Any(Drawable)
            && vargas.Vargas.Select(NotDrawn).Distinct(StringComparer.Ordinal).Count() == 1)
            notes.Add(new KundaliReportParagraph("All divisional charts: " + NotDrawn(vargas.Vargas[0])));
        else foreach (var varga in vargas.Vargas)
            AddChart(charts, notes, VargaTitle(varga), varga, degrees: false, planets: null, VargaArea(varga.Divisional));

        var blocks = new List<KundaliReportBlock>
        {
            new KundaliReportParagraph("The sixteen divisional charts, each read for one area of life."),
            new KundaliReportSubheading("Planets in each divisional chart"),
            new KundaliReportTable(header, rows, widths),
        };
        if (charts.Count > 0)
        {
            blocks.Add(new KundaliReportSubheading("All sixteen charts"));
            blocks.Add(new KundaliReportCharts(charts));
        }

        blocks.AddRange(notes);
        return new KundaliReportChapter("Divisional charts (Shodashvarga)", blocks);
    }

    /// <summary>The Bhava Chalit: where each bhava begins, its middle, the planets in it, and the aspects on it.</summary>
    public static KundaliReportChapter? Bhavas(KundaliBhavasSection? bhavas)
    {
        const string title = "Bhava Chalit";
        if (bhavas is null) return null;
        if (bhavas.Bhavas.Count == 0) return Unavailable(title, bhavas.Unsupported);
        var blocks = new List<KundaliReportBlock>
        {
            new KundaliReportParagraph("The twelve bhavas (houses) with the planets in each."),
            new KundaliReportTable(["Bhava", "Bhava begins", "Mid bhava", "Planets"],
                bhavas.Bhavas.Select(bhava => Row(Int(bhava.Number),
                    $"{bhava.StartSign} {DegreeInSign(bhava.StartLongitude)}",
                    $"{bhava.MidSign} {DegreeInSign(bhava.MidLongitude)}",
                    bhava.Planets.Count > 0 ? string.Join(", ", bhava.Planets) : None)).ToArray(),
                [0.7f, 1.7f, 1.7f, 3f]),
        };
        // Two bhavas with their middle in one sign cannot be drawn on a chart of twelve signs; the table still says it.
        if (bhavas.Bhavas.Select(bhava => bhava.MidSign).Distinct(StringComparer.Ordinal).Count() == 12)
        {
            blocks.Add(new KundaliReportCharts([new KundaliReportChart("Chalit chart",
                bhavas.Bhavas.ToDictionary(bhava => bhava.MidSign,
                    bhava => (IReadOnlyList<KundaliReportChartLabel>)bhava.Planets
                        .Select(planet => new KundaliReportChartLabel(Abbreviate(planet))).ToArray(),
                    StringComparer.Ordinal), bhavas.Bhavas[0].MidSign)
            {
                Caption = "Planets placed by bhava. The bhava number is shown in each house.", Numbered = true
            }]));
        }

        blocks.Add(new KundaliReportSubheading("Aspects on bhava madhya"));
        if (bhavas.Aspects is { } aspects)
        {
            blocks.Add(new KundaliReportParagraph("Aspect strength of each planet on the middle of each bhava, in "
                + "virupas (60 is a full aspect)."));
            var header = new List<string> { "Planet" };
            header.AddRange(Enumerable.Range(1, 12).Select(Int));
            blocks.Add(new KundaliReportTable(header, aspects.Rows.Select(row =>
                (IReadOnlyList<string>)new[] { row.Planet }.Concat(row.Virupas.Select(v => Number(v, "0"))).ToArray())
                .ToArray(), [2f, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1]));
            if (aspects.Unsupported.Count > 0)
                blocks.Add(new KundaliReportParagraph("Not calculated for "
                    + string.Join(", ", aspects.Unsupported.Select(gap => gap.Path.Split('.', '/')[^1])
                        .Distinct(StringComparer.Ordinal)) + ".", Muted: true));
        }
        else
        {
            blocks.Add(new KundaliReportParagraph(
                "Aspect strengths are not shown because a planet\u2019s position was not calculated."));
        }

        return new KundaliReportChapter(title, blocks);
    }

    /// <summary>KP: the cusp chart, planets and cusps with their four lords, and the significators.</summary>
    public static KundaliReportChapter? Kp(KundaliKpSection? kp)
    {
        const string title = "KP system";
        if (kp is null) return null;
        if (kp.Cusps.Count == 0 && kp.Planets.Count == 0) return Unavailable(title, kp.Unsupported);
        var blocks = new List<KundaliReportBlock>
        {
            new KundaliReportParagraph("Krishnamurti Paddhati: Placidus house cusps and planets under the KP ayanamsa, "
                + "each with its sign, star, sub and sub-sub lord."),
        };
        if (kp.Cusps.Count == 12)
        {
            blocks.Add(new KundaliReportCharts([new KundaliReportChart("KP cusp chart (bhava chart)",
                new Dictionary<string, IReadOnlyList<KundaliReportChartLabel>>(), null)
            {
                Houses = kp.Cusps.OrderBy(cusp => cusp.House).Select(cusp => new KundaliReportChartHouse(
                    $"{ShortSign(cusp.Sign)} {DegreeInSign(cusp.Longitude)}",
                    kp.Planets.Where(planet => planet.House == cusp.House).Select(planet =>
                        new KundaliReportChartLabel(Abbreviate(planet.Planet), planet.Retrograde == true ? "R" : ""))
                        .ToArray())).ToArray()
            }]));
        }

        blocks.Add(new KundaliReportSubheading("Planets"));
        blocks.Add(new KundaliReportTable(
            ["Planet", "Degree", "Nakshatra", "R", "House", "Sign lord", "Star lord", "Sub lord", "Sub-sub lord"],
            kp.Planets.Select(planet => Row(planet.Planet, $"{planet.Sign} {DmsFloor(planet.Longitude % 30)}",
                $"{planet.Nakshatra} ({Int(planet.Pada)})", planet.Retrograde == true ? "R" : "", Int(planet.House),
                planet.Lords.SignLord, planet.Lords.StarLord, planet.Lords.SubLord, planet.Lords.SubSubLord))
                .ToArray(), [1.05f, 1.75f, 1.75f, 0.4f, 0.8f, 1f, 1f, 1f, 1f]));
        blocks.Add(new KundaliReportSubheading("Cusps"));
        blocks.Add(new KundaliReportTable(
            ["Cusp", "Degree", "Nakshatra", "Sign lord", "Star lord", "Sub lord", "Sub-sub lord"],
            kp.Cusps.Select(cusp => Row(Int(cusp.House), $"{cusp.Sign} {DmsFloor(cusp.Longitude % 30)}",
                $"{cusp.Nakshatra} ({Int(cusp.Pada)})", cusp.Lords.SignLord, cusp.Lords.StarLord, cusp.Lords.SubLord,
                cusp.Lords.SubSubLord)).ToArray(), [0.7f, 1.7f, 1.8f, 1.1f, 1.1f, 1.1f, 1.1f]));
        if (kp.HouseSignificators.Count > 0)
        {
            blocks.Add(new KundaliReportSubheading("Significators by house"));
            blocks.Add(new KundaliReportParagraph("Strongest first: planets in the star of an occupant, occupants, "
                + "planets in the star of the cusp lord, the cusp lord."));
            blocks.Add(new KundaliReportTable(["House", "Level 1", "Level 2", "Level 3", "Level 4"],
                kp.HouseSignificators.Select(house => Row(Int(house.House), Names(house.OccupantsStar),
                    Names(house.Occupants), Names(house.OwnersStar), Names(house.Owners))).ToArray(),
                [0.7f, 2f, 1.7f, 2f, 1.4f]));
        }

        if (kp.PlanetSignificators.Count > 0)
        {
            blocks.Add(new KundaliReportSubheading("Significators by planet"));
            blocks.Add(new KundaliReportParagraph("Houses each planet signifies: where its star lord sits, where it "
                + "sits, what its star lord owns, what it owns."));
            blocks.Add(new KundaliReportTable(["Planet", "Star lord", "Level 1", "Level 2", "Level 3", "Level 4"],
                kp.PlanetSignificators.Select(planet => Row(planet.Planet, planet.StarLord, Numbers(planet.StarLordOccupies),
                    Numbers(planet.Occupies), Numbers(planet.StarLordOwns), Numbers(planet.Owns))).ToArray()));
        }

        return new KundaliReportChapter(title, blocks);
    }

    /// <summary>The Chara and Sthira karakas.</summary>
    public static KundaliReportChapter? Karakas(KundaliKarakasSection? karakas)
    {
        if (karakas is null || (karakas.Chara.Count == 0 && karakas.Sthira.Count == 0)) return null;
        var blocks = new List<KundaliReportBlock>
        {
            new KundaliReportParagraph("Chara karakas rank the planets by degrees travelled in their sign; Sthira "
                + "karakas are fixed."),
        };
        blocks.Add(new KundaliReportSubheading("Chara karakas"));
        if (karakas.Chara.Count == 0)
        {
            blocks.Add(Withheld(karakas.Unsupported, "Chara"));
        }
        else
        {
            blocks.Add(new KundaliReportParagraph("Scheme: " + KarakaScheme(karakas.Scheme), Muted: true));
            blocks.Add(new KundaliReportTable(["Karaka", "Planet"], karakas.Chara.Select(k => Row(KarakaRole(k.Role),
                $"{k.Graha} {DmsFloor(k.DegreesInSign)}" + (k.TiedWithPrevious ? " (tied with the karaka above)" : "")))
                .ToArray()));
        }

        if (karakas.Sthira.Count > 0)
        {
            blocks.Add(new KundaliReportSubheading("Sthira karakas"));
            blocks.Add(new KundaliReportTable(["Planet", "Signifies"],
                karakas.Sthira.Select(k => Row(k.Graha, Humanize(k.Signifies))).ToArray()));
        }

        return new KundaliReportChapter("Jaimini karakas", blocks);
    }

    /// <summary>Jaimini: the Karakamsa and its two charts, and the Arudha padas.</summary>
    public static KundaliReportChapter? Jaimini(KundaliJaiminiSection? jaimini)
    {
        const string title = "Jaimini";
        if (jaimini is null) return null;
        if (jaimini.Atmakaraka is null && jaimini.ArudhaPadas.Count == 0)
            return Unavailable(title, jaimini.Unsupported);
        var blocks = new List<KundaliReportBlock>
        {
            new KundaliReportParagraph("The Karakamsa and its two charts, and the Arudha padas. The Karakamsa is the "
                + "navamsa sign of the Atmakaraka."),
        };
        if (jaimini is { Atmakaraka: { } atma, KarakamsaSign: { } karakamsaSign })
            blocks.Add(new KundaliReportParagraph($"Atmakaraka {atma.Planet} \u00B7 Karakamsa {karakamsaSign}"));
        var charts = new List<KundaliReportChart>();
        if (jaimini.KarakamsaChart is { } karakamsa)
            charts.Add(FromKarakamsa("Karakamsa chart (Rashi placements, Karakamsa as first house)", karakamsa));
        if (jaimini.SwamsaChart is { } swamsa)
            charts.Add(FromKarakamsa("Swamsa chart (Navamsa placements, Karakamsa as first house)", swamsa));
        if (charts.Count > 0) blocks.Add(new KundaliReportCharts(charts));
        if (jaimini.ArudhaPadas.Count > 0)
        {
            blocks.Add(new KundaliReportSubheading("Arudha padas"));
            blocks.Add(new KundaliReportTable(["Pada", "House", "Sign", "Lord"],
                jaimini.ArudhaPadas.Select(pada => Row(pada.House == 12 ? $"{pada.Pada} (Upapada)" : pada.Pada,
                    Int(pada.House), pada.Sign, pada.Lord)).ToArray()));
        }

        if (jaimini.ArudhaChart is { } arudha)
            blocks.Add(new KundaliReportCharts([SignChart("Arudha chart (from the Lagna)", arudha)]));
        return new KundaliReportChapter(title, blocks);
    }

    /// <summary>The upagrahas and where they fall in the Rashi chart.</summary>
    public static KundaliReportChapter? Upagrahas(KundaliUpagrahasSection? upagrahas)
    {
        const string title = "Upagrahas";
        if (upagrahas is null) return null;
        if (upagrahas.Upagrahas.Count == 0) return Unavailable(title, upagrahas.Unsupported);
        var blocks = new List<KundaliReportBlock>
        {
            new KundaliReportParagraph("Sensitive points derived from the Sun, and Gulika and Mandi from the birth day "
                + "and night."),
        };
        if (upagrahas.TimeBasedReason is not null)
            blocks.Add(new KundaliReportParagraph("Gulika and Mandi are not shown: they need a validated ascendant and "
                + "a sunrise and sunset on the birth day.", Muted: true));
        blocks.Add(new KundaliReportSubheading("Upagraha positions"));
        blocks.Add(new KundaliReportTable(["Upagraha", "From", "Longitude", "Sign", "Degree in sign", "Nakshatra"],
            upagrahas.Upagrahas.Select(u => Row(Humanize(u.Name),
                string.Equals(u.Basis, "sun", StringComparison.OrdinalIgnoreCase) ? "Sun" : "Birth time",
                DmsFloor(u.Longitude), u.Sign,
                DmsFloor((double)u.DegreeWithinSign), $"{u.Nakshatra} (pada {Int(u.Pada)})")).ToArray()));
        if (upagrahas.Chart is { } chart)
            blocks.Add(new KundaliReportCharts([SignChart("Rashi chart with upagrahas", chart)]));
        return new KundaliReportChapter(title, blocks);
    }

    // ------------------------------------------------------------------------------------------------ planets

    /// <summary>Position, dignity and motion of every planet, then combustion, relationships and aspects.</summary>
    public static KundaliReportChapter? Planets(KundaliPlanetsSection? planets)
    {
        if (planets is null || (planets.Planets.Count == 0 && planets.Ascendant is null)) return null;
        var rows = new List<IReadOnlyList<string>>();
        if (planets.Ascendant is { } asc)
            rows.Add(Row("Ascendant", asc.Sign, DmsFloor((double)asc.DegreeInSign),
                $"{asc.Nakshatra}, pada {Int(asc.Pada)}", asc.NakshatraLord, asc.SignLord, "1", None, None));
        rows.AddRange(planets.Planets.Select(planet => Row(planet.Planet, planet.Sign,
            DmsFloor((double)planet.DegreeInSign),
            planet.Nakshatra is null ? NotAvailable
                : planet.Pada is { } pada ? $"{planet.Nakshatra}, pada {Int(pada)}" : planet.Nakshatra,
            planet.NakshatraLord ?? None, planet.SignLord ?? None,
            planet.House is { } house ? Int(house) : None, Dignity(planet.Dignity), Motion(planet.Retrograde))));

        var blocks = new List<KundaliReportBlock>
        {
            new KundaliReportTable(
                ["Planet", "Sign", "Degree", "Nakshatra / pada", "Nakshatra lord", "Sign lord", "House", "Dignity",
                    "Motion"],
                rows, [1.05f, 1.15f, 1.05f, 1.7f, 1f, 0.9f, 0.75f, 1.2f, 1.1f]),
        };
        if (planets.Planets.Count > 0)
        {
            blocks.Add(new KundaliReportSubheading("Combustion, relationships and aspects"));
            blocks.Add(new KundaliReportTable(["Planet", "Combustion", "Relationships", "Aspects"],
                planets.Planets.Select(planet => Row(planet.Planet, Combustion(planet), Relationships(planet),
                    Aspects(planet, planets.Planets))).ToArray(), [0.8f, 1.7f, 2.1f, 3f]));
        }

        return new KundaliReportChapter("Planetary positions", blocks);
    }

    private static string Combustion(KundaliPlanetDetail planet)
    {
        if (planet.Planet == "Sun") return "Not combust: the Sun is the reference body and is never combust";
        if (planet.Combust is not { } combust) return NotAvailable;
        var state = combust ? "Combust" : "Not combust";
        if (planet.SunDistance is not { } distance) return state;
        var basis = $"{state}: {Number(distance, "0.0")}\u00B0 from the Sun; ";
        return planet.CombustionOrb is { } orb
            ? basis + $"limit {Number(orb, "0.##")}\u00B0"
            : basis + "the nodes have no combustion limit";
    }

    private static string Relationships(KundaliPlanetDetail planet)
    {
        var parts = new List<string>();
        if (planet.SignLord == planet.Planet)
            parts.Add("In its own sign");
        else if (planet.SignLord is { } lord)
            parts.Add(planet.SignLordRelation is { } relation
                ? $"Sign lord {lord}: {Humanize(relation.Compound)} (natural {Humanize(relation.Natural)}, temporal "
                    + $"{Humanize(relation.Temporal)})"
                : planet.Planet is "Rahu" or "Ketu"
                    ? $"Sign lord {lord}; friendship is not defined for Rahu and Ketu"
                    : $"Sign lord {lord}");
        if (planet.Conjunctions is { } with)
            parts.Add(with.Count > 0 ? "With " + string.Join(", ", with) : "No graha in the same sign");
        return parts.Count > 0 ? string.Join(". ", parts) : None;
    }

    private static string Aspects(KundaliPlanetDetail planet, IReadOnlyList<KundaliPlanetDetail> all)
    {
        var parts = new List<string>();
        var signs = planet.AspectedSigns ?? planet.Aspects.Select(aspect => aspect.To).ToArray();
        if (signs.Count > 0)
        {
            parts.Add($"Aspects {string.Join(", ", signs)}"
                + (planet.AspectedHouses is { Count: > 0 } houses ? $" (house {Numbers(houses)})" : ""));
            // The page names the planets standing in the aspected signs.
            var aspected = all.Where(other => signs.Contains(other.Sign)).Select(other => other.Planet).ToArray();
            parts.Add("Grahas aspected: " + (aspected.Length > 0 ? string.Join(", ", aspected) : "None"));
        }
        else
        {
            parts.Add("No aspects");
        }

        if (planet.AspectedBy is { } by)
            parts.Add("Aspected by: " + (by.Count > 0 ? string.Join(", ", by) : "None"));
        return string.Join(". ", parts);
    }

    /// <summary>Permanent, temporal and five-fold friendship, each as a matrix.</summary>
    public static KundaliReportChapter? Friendship(KundaliFriendshipSection? friendship)
    {
        if (friendship is null || friendship.Relations.Count == 0) return null;
        var blocks = new List<KundaliReportBlock>
        {
            new KundaliReportParagraph("How each planet (row) regards another (column)."),
        };
        foreach (var (title, read) in new (string, Func<KundaliGrahaRelation, string?>)[]
                 {
                     ("Permanent friendship", relation => relation.Natural),
                     ("Temporal friendship", relation => relation.Temporal),
                     ("Five-fold friendship", relation => relation.Compound),
                 })
        {
            if (friendship.Relations.All(relation => read(relation) is null)) continue;
            var header = new List<string> { "Planet" };
            header.AddRange(friendship.Grahas);
            blocks.Add(new KundaliReportSubheading(title));
            blocks.Add(new KundaliReportTable(header, friendship.Grahas.Select(from =>
                (IReadOnlyList<string>)new[] { from }.Concat(friendship.Grahas.Select(to => from == to
                    ? None
                    : friendship.Relations.FirstOrDefault(r => r.From == from && r.To == to) is { } relation
                        && read(relation) is { } value ? Humanize(value) : None)).ToArray()).ToArray()));
        }

        return new KundaliReportChapter("Planetary friendship", blocks);
    }

    /// <summary>The Baladi, Jagradadi and Deeptadi avasthas.</summary>
    public static KundaliReportChapter? Avasthas(KundaliAvasthasSection? avasthas) =>
        avasthas is null || avasthas.Grahas.Count == 0 ? null : new KundaliReportChapter("Avasthas",
        [
            new KundaliReportParagraph("Baladi, Jagradadi and Deeptadi state of each planet."),
            new KundaliReportTable(["Planet", "Baladi", "Jagradadi", "Deeptadi"],
                avasthas.Grahas.Select(g => Row(g.Graha, Avastha(g.Baladi), Avastha(g.Jagradadi),
                    string.Join(", ", g.DeeptadiOverlays.Prepend(g.Deeptadi).Select(Avastha)))).ToArray(),
                [1f, 1.6f, 1.6f, 3f]),
        ]);

    // ------------------------------------------------------------------------------------------------- dashas

    /// <summary>The mahadashas, the running periods, and the sub-periods of every mahadasha.</summary>
    public static KundaliReportChapter? Dashas(KundaliDashaTimeline? timeline,
        IReadOnlyList<KundaliDashaPeriods> antardashas)
    {
        if (timeline is null) return null;
        var title = $"{Humanize(timeline.System)} dasha";
        if (timeline.Mahadashas.Count == 0) return Unavailable(title, timeline.Unsupported);
        var tz = timeline.DisplayTimezone;
        var blocks = new List<KundaliReportBlock>();
        if (timeline.MoonLongitude is { } moon)
            blocks.Add(new KundaliReportParagraph($"Starting from Moon at {Number(moon, "0.##")}\u00B0 sidereal"));
        if (string.Equals(timeline.System, "vimshottari", StringComparison.OrdinalIgnoreCase))
            blocks.Add(new KundaliReportParagraph(Balance(timeline.Mahadashas[0])));

        blocks.Add(new KundaliReportSubheading("Running now"));
        blocks.Add(timeline.PeriodPath.Count > 0
            ? new KundaliReportTable(["Level", "Lord", "From", "Until"], timeline.PeriodPath.Select(period =>
                Row(DashaLevel(period.Level), period.Lord, Date(period.StartUtc, tz), Date(period.EndUtc, tz)))
                .ToArray())
            : new KundaliReportParagraph("No period is running now in the calculated span."));

        blocks.Add(new KundaliReportSubheading("Mahadashas"));
        blocks.Add(new KundaliReportTable(["Mahadasha", "From", "Until"], timeline.Mahadashas.Select(dasha =>
            Row(dasha.Lord, Date(dasha.StartUtc, tz), Date(dasha.EndUtc, tz))).ToArray()));

        foreach (var periods in antardashas.Where(periods => periods.Periods.Count > 0 && periods.Chain.Count > 0))
        {
            var lord = periods.Chain[^1].Lord;
            blocks.Add(new KundaliReportSubheading($"{lord}: sub-periods"));
            blocks.Add(new KundaliReportTable(["Antardasha", "From", "Until"], periods.Periods.Select(dasha =>
                Row($"{lord} / {dasha.Lord}", Date(dasha.StartUtc, tz), Date(dasha.EndUtc, tz))).ToArray()));
        }

        return new KundaliReportChapter(title, blocks);
    }

    /// <summary>What was left of the first mahadasha at birth, in the page's years of 365.25 days and twelve equal
    /// months.</summary>
    private static string Balance(KundaliDasha first)
    {
        const double year = 365.25;
        var days = (first.EndUtc - first.StartUtc).TotalDays;
        var years = Math.Floor(days / year);
        var rest = days - (years * year);
        var months = Math.Floor(rest / (year / 12));
        return string.Create(CultureInfo.InvariantCulture, $"Balance at birth: {first.Lord} {years:0} years, "
            + $"{months:0} months, {Math.Floor(rest - (months * (year / 12))):0} days");
    }

    // ---------------------------------------------------------------------------------------------- strength

    private static readonly string[] BalaComponents = ["Sthana", "Dig", "Kala", "Chesta", "Naisargika", "Drik"];

    private static readonly (string Part, string Label)[] SthanaParts =
    [
        ("Uchcha", "Uchcha (exaltation)"), ("Saptavargaja", "Saptavargaja (seven vargas)"),
        ("Ojayugma", "Ojayugma (odd / even)"), ("Kendradi", "Kendradi (angular)"),
        ("Drekkana", "Drekkana (decanate)"),
    ];

    private static readonly (string Part, string Label)[] KalaParts =
    [
        ("Natonnata", "Natonnata (day / night)"), ("Paksha", "Paksha (lunar phase)"),
        ("Tribhaga", "Tribhaga (third of day)"), ("Abda", "Abda (year lord)"), ("Masa", "Masa (month lord)"),
        ("Vara", "Vara (weekday lord)"), ("Hora", "Hora (hour lord)"), ("Ayana", "Ayana (declination)"),
        ("Yuddha", "Yuddha (planetary war)"),
    ];

    /// <summary>Shadbala per planet, its full breakdown, and Bhava Bala per house.</summary>
    public static KundaliReportChapter? Bala(KundaliBalaSection? bala)
    {
        const string title = "Shadbala and Bhava Bala";
        if (bala is null) return null;
        if (bala.Shadbala.Count == 0 && bala.BhavaBala.Count == 0) return Unavailable(title, bala.Unsupported);
        var blocks = new List<KundaliReportBlock>
        {
            new KundaliReportParagraph("Planetary strength (Shadbala) and house strength (Bhava Bala). The two are "
                + "separate measures and are not added together."),
        };
        if (bala.Shadbala.Count > 0)
        {
            blocks.Add(new KundaliReportSubheading("Shadbala \u2014 planetary strength"));
            blocks.Add(new KundaliReportTable(["Planet", .. BalaComponents, $"Total ({bala.Unit.ToLowerInvariant()})"],
                bala.Shadbala.Select(planet => (IReadOnlyList<string>)
                [
                    planet.Planet, .. BalaComponents.Select(component => Component(planet, component)),
                    Number(planet.Total, "0.00") + (planet.RatioToThreshold is { } ratio
                        ? $" ({Number(ratio, "0.00")}\u00D7 required)" : ""),
                ]).ToArray(), [1.1f, 1f, 1f, 1f, 1f, 1.15f, 1f, 2f]));
            foreach (var withheld in bala.Shadbala.Where(planet => planet.ComponentsWithheld.Count > 0)
                         .Select(planet => string.Join(", ", planet.ComponentsWithheld.Select(Humanize)))
                         .Distinct(StringComparer.Ordinal))
                blocks.Add(new KundaliReportParagraph($"Partial total \u2014 {withheld} is not calculated, so this is "
                    + "not a required-rupas verdict.", Muted: true));
            if (bala.Shadbala.Any(planet => planet.ComponentParts.Count > 0)) blocks.AddRange(Breakdown(bala.Shadbala));
        }

        if (bala.BhavaBala.Count > 0)
        {
            blocks.Add(new KundaliReportSubheading("Bhava Bala \u2014 house strength"));
            string Part(KundaliBhavaBalaHouse house, string component) =>
                house.Components.FirstOrDefault(pair => string.Equals(pair.Key, component,
                    StringComparison.OrdinalIgnoreCase)) is { Key: not null } found
                    ? Number(found.Value, "0.00") : "Withheld";
            blocks.Add(new KundaliReportTable(
                ["House", "Lord (Adhipati)", "Directional (Dig)", "Aspects (Drishti)", "Total", "Total (virupas)",
                    "Rank"],
                bala.BhavaBala.Select(house => Row($"House {Int(house.House)}", Part(house, "Adhipati"),
                    Part(house, "Dig"), Part(house, "Drishti"), Number(house.Total, "0.00"),
                    Number(house.Total * VirupasPerRupa, "0.0"), house.Rank is { } rank ? Int(rank) : None))
                    .ToArray()));
        }

        return new KundaliReportChapter(title, blocks);
    }

    /// <summary>A component as the page shows it: a number only when it was computed.</summary>
    private static string Component(KundaliShadbalaPlanet planet, string component, double scale = 1,
        string format = "0.00") =>
        planet.ComponentStates.GetValueOrDefault(component) switch
        {
            "placeholder" => "Not measured",
            "computed" when planet.Components.TryGetValue(component, out var value) => Number(value * scale, format),
            _ => "Withheld"
        };

    private static IEnumerable<KundaliReportBlock> Breakdown(IReadOnlyList<KundaliShadbalaPlanet> planets)
    {
        IReadOnlyList<string> Line(string label, Func<KundaliShadbalaPlanet, string> cell) =>
            [label, .. planets.Select(cell)];

        IReadOnlyList<string> SubPart(string component, string part, string label) => Line(label, planet =>
            planet.ComponentsWithheld.Contains(component) || planet.ComponentsWithheld.Contains(part)
                ? "Withheld"
                : planet.ComponentParts.GetValueOrDefault(component)?.FirstOrDefault(found => found.Name == part)
                    is { } value ? Number(value.Virupas, "0.0") : None);

        IReadOnlyList<string> Whole(string component, string label) =>
            Line(label, planet => Component(planet, component, VirupasPerRupa, "0.0"));

        string Value(double? value, string format) => value is { } v ? Number(v, format) : None;

        var rows = new List<IReadOnlyList<string>>();
        rows.AddRange(SthanaParts.Select(part => SubPart("Sthana", part.Part, part.Label)));
        rows.Add(Whole("Sthana", "Total Sthana Bala"));
        rows.Add(Whole("Dig", "Dig"));
        rows.AddRange(KalaParts.Select(part => SubPart("Kala", part.Part, part.Label)));
        rows.Add(Whole("Kala", "Total Kala Bala"));
        rows.AddRange(new[] { "Chesta", "Naisargika", "Drik" }.Select(component => Whole(component, component)));
        rows.Add(Line("Total Shadbala (virupas)", planet => Number(planet.Total * VirupasPerRupa, "0.0")));
        rows.Add(Line("Total Shadbala (rupas)", planet => Number(planet.Total, "0.00")));
        rows.Add(Line("Minimum required (rupas)", planet => Value(planet.RequiredRupas, "0.0")));
        rows.Add(Line("Ratio to minimum", planet => Value(planet.RatioToThreshold, "0.00")));
        rows.Add(Line("Relative rank", planet => planet.Rank is { } rank ? Int(rank) : None));
        rows.Add(Line("Ishta Phala", planet => Value(planet.IshtaPhala, "0.0")));
        rows.Add(Line("Kashta Phala", planet => Value(planet.KashtaPhala, "0.0")));

        yield return new KundaliReportSubheading("Shadbala in detail");
        yield return new KundaliReportParagraph("Every part of each planet\u2019s strength, in virupas (60 virupas make "
            + "1 rupa). Rank compares each planet\u2019s total with its required minimum; Ishta and Kashta Phala show "
            + "its capacity for good and for difficulty (0\u201360).");
        yield return new KundaliReportTable(["Measure", .. planets.Select(planet => planet.Planet)], rows,
            [2.4f, .. planets.Select(_ => 1f)]);
    }

    /// <summary>Bindus per planet and sign, their total for every sign, and who gave each of them.</summary>
    public static KundaliReportChapter? Ashtakavarga(KundaliAshtakavargaSection? ashtakavarga)
    {
        const string title = "Ashtakavarga";
        if (ashtakavarga is null) return null;
        if (ashtakavarga.Bhinna.Count == 0 && ashtakavarga.Sarva.Count == 0)
            return Unavailable(title, ashtakavarga.Unsupported);
        float[] widths = [1.7f, .. Enumerable.Repeat(0.85f, 12), 1f];
        var order = InOrder(ashtakavarga.Bhinna.Keys);
        var rows = order.Select(planet => (IReadOnlyList<string>)
        [
            planet, .. ashtakavarga.Bhinna[planet].Select(Int),
            Int(ashtakavarga.Totals.PerPlanet.TryGetValue(planet, out var total)
                ? total : ashtakavarga.Bhinna[planet].Sum()),
        ]).ToList();
        if (ashtakavarga.Sarva.Count > 0)
            rows.Add(["Sarva", .. ashtakavarga.Sarva.Select(Int), Int(ashtakavarga.Totals.GrandTotal)]);

        var blocks = new List<KundaliReportBlock>
        {
            new KundaliReportParagraph("Bindu counts per sign for each planet (Bhinnashtakavarga) and their total for "
                + "every sign (Sarvashtakavarga)."),
            new KundaliReportParagraph($"Total bindus: {Int(ashtakavarga.Totals.GrandTotal)}"),
        };
        if (ashtakavarga.Sarva.Count == 12)
        {
            blocks.Add(new KundaliReportCharts([new KundaliReportChart("Sarva",
                KundaliSigns.All.Select((sign, index) => (sign, index)).ToDictionary(pair => pair.sign,
                    pair => (IReadOnlyList<KundaliReportChartLabel>)
                        [new KundaliReportChartLabel(Int(ashtakavarga.Sarva[pair.index]))], StringComparer.Ordinal),
                null) { Caption = "Sarvashtakavarga: total bindus in each sign.", FixedSigns = true }]));
        }

        blocks.Add(new KundaliReportTable(["Planet", .. SignShort, "Total"], rows, widths));
        if (ashtakavarga is { StrongThreshold: { } strong, Sarva.Count: 12 })
        {
            var weak = KundaliSigns.All.Where((_, index) => ashtakavarga.Sarva[index] < strong).ToArray();
            if (weak.Length > 0)
                blocks.Add(new KundaliReportParagraph($"Weak signs: {string.Join(", ", weak)}."));
        }

        if (ashtakavarga.Prastara is { Count: > 0 } prastara)
        {
            blocks.Add(new KundaliReportSubheading("Prastharashtakavarga"));
            blocks.Add(new KundaliReportParagraph("For each planet, which of the eight contributors (the seven planets "
                + "and the Lagna) gives it a bindu in each sign. The bottom row is that planet\u2019s "
                + "Bhinnashtakavarga."));
            foreach (var planet in InOrder(prastara.Keys))
            {
                var given = prastara[planet];
                var contributors = InOrder(given.Keys).Select(contributor => (IReadOnlyList<string>)
                [
                    contributor == "Ascendant" ? "Lagna" : contributor,
                    .. given[contributor].Select(bindu => bindu > 0 ? "1" : "\u00B7"), Int(given[contributor].Sum()),
                ]).ToList();
                if (ashtakavarga.Bhinna.TryGetValue(planet, out var bhinna))
                    contributors.Add(["Bindus (Bhinna)", .. bhinna.Select(Int), Int(bhinna.Sum())]);
                blocks.Add(new KundaliReportSubheading($"{planet}: {Int(given.Values.Sum(row => row.Sum()))} bindus"));
                blocks.Add(new KundaliReportTable(["Contributor", .. SignShort, "Total"], contributors, widths));
            }
        }

        return new KundaliReportChapter(title, blocks);
    }

    // ----------------------------------------------------------------------------------------------- transits

    /// <summary>Where every planet is now, drawn beside the birth chart.</summary>
    public static KundaliReportChapter? Gochar(KundaliGocharSection? gochar, KundaliChartsSection? natal)
    {
        if (gochar is null || gochar.Grahas.Count == 0) return null;
        var tz = gochar.DisplayTimezone;
        var blocks = new List<KundaliReportBlock>
        {
            new KundaliReportParagraph("Where every graha is at the moment shown, drawn beside the birth chart with the "
                + "birth Lagna as the first house. Houses are counted from the birth Lagna and from the birth Moon; "
                + "bindus are the birth Ashtakavarga points of the sign being transited."),
            new KundaliReportParagraph($"Positions for {DateAndTime(gochar.At, tz)} ({tz})", Muted: true),
            new KundaliReportFacts([
                new KundaliReportFact("Tarabala (Moon\u2019s star)", gochar.Tara is { } tara
                    ? $"{Int(tara.Position)} \u00B7 {tara.Name}. {Humanize(tara.Quality)} \u00B7 from "
                        + $"{tara.JanmaNakshatra} to {tara.TransitNakshatra}"
                    : "Not available for this profile."),
                new KundaliReportFact("Chandrabala (Moon\u2019s sign)", gochar.ChandraBala is { } chandra
                    ? $"House {Int(chandra.HouseFromMoon)} from the birth Moon. "
                        + (chandra.Favourable ? "Favourable" : "Unfavourable")
                    : "Not available for this profile."),
            ]),
        };
        var charts = new List<KundaliReportChart>
        {
            new("Transit chart", gochar.Grahas.GroupBy(graha => graha.Sign, StringComparer.Ordinal).ToDictionary(
                    sign => sign.Key, sign => (IReadOnlyList<KundaliReportChartLabel>)sign
                        .Select(graha => new KundaliReportChartLabel(Abbreviate(graha.Graha))).ToArray(),
                    StringComparer.Ordinal), gochar.NatalLagnaSign)
                { Caption = LagnaCaption(gochar.NatalLagnaSign) },
        };
        var notes = new List<KundaliReportBlock>();
        if (natal is not null) AddChart(charts, notes, "Birth chart", natal, degrees: false, planets: null);
        blocks.Add(new KundaliReportCharts(charts));
        blocks.AddRange(notes);
        blocks.Add(new KundaliReportTable(
            ["Planet", "Sign", "Degree", "Nakshatra (pada)", "Motion", "House from Lagna", "House from Moon",
                "SAV bindus", "Own BAV bindus"],
            gochar.Grahas.Select(g => Row(g.Graha, g.Sign, DegreeInSign(g.Longitude), $"{g.Nakshatra} ({Int(g.Pada)})",
                Motion(g.IsRetrograde), g.HouseFromLagna is { } fromLagna ? Int(fromLagna) : None,
                Int(g.HouseFromMoon), g.SavBindus is { } sav ? Int(sav) : None,
                g.BavBindus is { } bav ? Int(bav) : None)).ToArray(),
            [1f, 1.2f, 0.9f, 1.8f, 1.2f, 0.9f, 0.9f, 0.9f, 1f]));
        return new KundaliReportChapter("Gochar \u2014 transits against your birth chart", blocks);
    }

    /// <summary>Saturn and Jupiter through the signs, Sade Sati, and the dated ingresses.</summary>
    public static KundaliReportChapter? Transits(KundaliTransitsSection? transits)
    {
        if (transits is null) return null;
        var tz = transits.Timezone;
        var blocks = new List<KundaliReportBlock>
        {
            new KundaliReportParagraph($"As at {DateAndTime(transits.ReferenceInstant, tz)}.", Muted: true),
            new KundaliReportSubheading("Current transits"),
        };
        foreach (var (name, graha) in new[] { ("Saturn", transits.Saturn), ("Jupiter", transits.Jupiter) })
        {
            blocks.Add(new KundaliReportSubheading(name));
            if (graha is null)
            {
                blocks.Add(new KundaliReportParagraph($"Transit data for {name} is not available for this profile."));
                continue;
            }

            blocks.Add(new KundaliReportFacts([
                Stated("Sign", graha.Sign),
                Stated("Longitude", graha.Longitude is { } longitude ? Number(longitude, "0.00") + "\u00B0" : null),
                Stated("Motion", graha.IsRetrograde is { } retrograde ? Motion(retrograde) : null),
            ]));
            if (graha.Windows.Count > 0)
                blocks.Add(new KundaliReportTable(["Sign", "From", "Until"], graha.Windows
                    .Select(window => Row(window.Sign, Date(window.StartUtc, tz), Date(window.EndUtc, tz)))
                    .ToArray()));
        }

        blocks.Add(new KundaliReportSubheading("Sade Sati"));
        blocks.AddRange(SadeSati(transits, tz));
        blocks.Add(new KundaliReportSubheading("Dated transits"));
        blocks.Add(transits.DatedTransit.Count == 0
            ? new KundaliReportParagraph("No dated transit events were reported for this range.")
            : new KundaliReportTable(["Planet", "Event", "Sign", "When"], transits.DatedTransit.Select(transit => Row(
                transit.Graha, (transit.EventType.EndsWith("egress", StringComparison.Ordinal) ? "Leaves " : "Enters ")
                    + transit.Sign, transit.Sign, DateAndTime(transit.AtUtc, tz))).ToArray()));
        return new KundaliReportChapter("Transits, Sade Sati and alerts", blocks);
    }

    private static IEnumerable<KundaliReportBlock> SadeSati(KundaliTransitsSection transits, string tz)
    {
        // A gap is tested first: it also arrives without an interval, and must not read as "no period applies".
        if (transits.Unsupported.FirstOrDefault(gap => gap.Path == nameof(KundaliTransitsSection.SadeSati)
                && gap.Reason != KundaliUnsupportedReasons.NoIntervalInSpan) is { } gap)
        {
            yield return new KundaliReportParagraph(
                $"Sade Sati could not be calculated ({SectionReason(gap.Reason)}).");
            yield break;
        }

        if (transits.SadeSati is not { } sadeSati)
        {
            yield return new KundaliReportParagraph("No Sade Sati period applies to this profile.");
            yield break;
        }

        if (!sadeSati.Active)
        {
            yield return new KundaliReportParagraph(sadeSati.StartUtc > transits.ReferenceInstant
                ? $"Sade Sati begins {Date(sadeSati.StartUtc, tz)}."
                : "This profile is not in a Sade Sati phase at the reference instant.");
            yield break;
        }

        yield return new KundaliReportFacts([
            Stated("Phase", SadeSatiPhase(sadeSati.Phase)), Stated("Moon sign", sadeSati.MoonSign),
            Stated("Status", "Active"),
            Stated("Observed", $"{Date(sadeSati.StartUtc, tz)} to {Date(sadeSati.EndUtc, tz)}"),
        ]);
        if (sadeSati.IsPartial)
            yield return new KundaliReportParagraph("This window was cut short at the edge of the calculation range. "
                + "The dates above are the limit of what was calculated, not the beginning or end of the phase.",
                Muted: true);
        if (sadeSati.Phases.Count > 0)
            yield return new KundaliReportTable(["Phase", "Sign", "From", "Until"], sadeSati.Phases.Select(phase => Row(
                SadeSatiPhase(phase.Phase), phase.Sign, Date(phase.StartUtc, tz), Date(phase.EndUtc, tz))).ToArray());
    }

    /// <summary>The annual chart: the values of the current Varsha year.</summary>
    public static KundaliReportChapter? Varshaphal(KundaliVarshaphalSection? varshaphal)
    {
        const string title = "Annual chart (Varshaphal)";
        if (varshaphal is null) return null;
        if (varshaphal.Chart is not { } chart)
            return new KundaliReportChapter(title, [new KundaliReportParagraph("The annual chart is not available yet. "
                + Sentence(SectionReason(varshaphal.Reason)))]);

        var ascendant = chart.AnnualAscendantSiderealLongitude is { } degrees ? SignAndDegree(degrees) : null;
        var rows = new List<IReadOnlyList<string>>
        {
            Row("Solar return (UTC)", chart.ReturnInstantUtc.UtcDateTime.ToString("MMM d, yyyy, HH:mm:ss",
                CultureInfo.InvariantCulture)),
            Row("Completed years", Int(chart.CompletedYears)),
            Row("Natal Sun (sidereal)", SignAndDegree(chart.NatalSunSiderealLongitude)),
            Row("Ayanamsa", $"{Ayanamsa(chart.Ayanamsa)} {Number(chart.AyanamsaDegrees, "0.0000")}\u00B0"),
        };
        rows.AddRange(chart.Grahas.Select(graha => Row($"{graha.Graha} at the return",
            SignAndDegree(graha.SiderealLongitude, graha.Sign))));
        if (ascendant is not null) rows.Add(Row("Annual ascendant", ascendant));
        if (chart.MunthaSign is { } muntha) rows.Add(Row("Muntha", muntha));
        if (chart.YearLord is { } yearLord) rows.Add(Row("Lord of the year", yearLord));

        var blocks = new List<KundaliReportBlock>
        {
            new KundaliReportParagraph($"Varsha year {Int(chart.Year)}: the chart cast for the Sun's return to its "
                + "birth position."),
        };
        if (ascendant is not null) blocks.Add(new KundaliReportParagraph($"Annual ascendant: {ascendant}."));
        blocks.Add(new KundaliReportTable(["Value", "Result"], rows));
        if (chart.Withheld.Count > 0)
        {
            blocks.Add(new KundaliReportSubheading("Values the calculation did not provide"));
            blocks.AddRange(chart.Withheld.Select(gap => new KundaliReportParagraph(
                $"{AnnualPath(gap.Path)} was not provided ({FieldReason(gap.Reason)}).")));
        }

        return new KundaliReportChapter(title, blocks);
    }

    // -------------------------------------------------------------------------------------------------- yogas

    /// <summary>Yogas and doshas with their verdict and, where there is one, the explanation.</summary>
    public static KundaliReportChapter? Yogas(KundaliYogasSection? yogas)
    {
        const string title = "Yogas and doshas";
        if (yogas is null) return null;
        var all = yogas.Evaluated.Concat(yogas.NotEvaluated).ToArray();
        if (all.Length == 0)
            return yogas.Unsupported.Count > 0
                ? Unavailable(title, yogas.Unsupported)
                : new KundaliReportChapter(title,
                    [new KundaliReportParagraph("No yogas or doshas were found for this profile.")]);

        var blocks = new List<KundaliReportBlock>();
        var natal = all.Where(yoga => yoga.Scope != "transit").ToArray();
        var transit = all.Where(yoga => yoga.Scope == "transit").ToArray();
        if (natal.Length > 0) blocks.Add(Findings(natal));
        if (transit.Length > 0)
        {
            blocks.Add(new KundaliReportSubheading("Transit findings"));
            blocks.Add(new KundaliReportParagraph("Transit findings describe the sky at a specific moment and are not "
                + "permanent natal findings."));
            blocks.Add(Findings(transit));
        }

        return new KundaliReportChapter(title, blocks);
    }

    private static KundaliReportTable Findings(IEnumerable<KundaliYogaAssessment> yogas)
    {
        var rows = yogas.Select(yoga => yoga.Status switch
        {
            "satisfied" => Row(yoga.Name, "Present", yoga.Interpretation ?? ""),
            "not-satisfied" => Row(yoga.Name, "Not present", ""),
            _ => Row(yoga.Name, "Cannot be determined", yoga.ReasonText ?? "")
        }).ToArray();
        return rows.All(row => row[2].Length == 0)
            ? new(["Yoga or dosha", "Result"], rows.Select(row => Row(row[0], row[1])).ToArray())
            : new(["Yoga or dosha", "Result", "Explanation"], rows, [2f, 1.3f, 4.7f]);
    }

    /// <summary>Predictions and remedies are not offered yet, on the pages or here.</summary>
    public static KundaliReportChapter ComingSoon() => new(KundaliReportPdfWriter.TitleOf(KundaliSections.Interpretations),
        [new KundaliReportParagraph(ComingSoonText)]);

    internal const string ComingSoonText = "AI predictions and remedies are coming soon.";

    // -------------------------------------------------------------------------------------------- fallback

    /// <summary>A record with no dedicated layout, as indented lines.</summary>
    public static KundaliReportChapter? Generic(string title, object? record)
    {
        var lines = KundaliReportSectionFormatter.Format(record);
        return lines.Count == 0 ? null : new KundaliReportChapter(title, [new KundaliReportLines(lines)]);
    }

    // ------------------------------------------------------------------------------------------------ wording

    /// <summary>A section the calculation could not build, in the page's words.</summary>
    private static KundaliReportChapter Unavailable(string title, IReadOnlyList<KundaliUnsupportedField> unsupported) =>
        new(title, [new KundaliReportParagraph("This section could not be calculated: "
            + SectionReason(unsupported.Count > 0 ? unsupported[0].Reason : null) + ".")]);

    /// <summary>Why a whole section is missing (web <c>kundali.assessment.reason</c>).</summary>
    private static string SectionReason(string? code) => code switch
    {
        KundaliUnsupportedReasons.BirthTimeUnknown => "no birth time is recorded on this profile",
        KundaliUnsupportedReasons.BirthTimeApproximate => "the birth time is only approximate",
        KundaliUnsupportedReasons.RequiresExactBirthTime => "an exact birth time is required",
        KundaliUnsupportedReasons.UnvalidatedReference =>
            "the ascendant this calculation needs has not been validated, so this section cannot be built",
        KundaliUnsupportedReasons.RuleNotImplemented => "this is not calculated yet",
        _ => "temporarily unavailable"
    };

    /// <summary>Why one value is missing (web <c>kundali.reason</c>).</summary>
    private static string FieldReason(string code) => code switch
    {
        KundaliUnsupportedReasons.BirthTimeUnknown => "no birth time was recorded",
        KundaliUnsupportedReasons.BirthTimeApproximate => "the birth time is only approximate",
        KundaliUnsupportedReasons.RequiresExactBirthTime => "an exact birth time is required",
        KundaliUnsupportedReasons.UnvalidatedReference =>
            "the calculation exists but has not been independently checked yet",
        _ => "not calculated for this chart"
    };

    private static string DetailsReason(string code) => code switch
    {
        "no-cited-source" => "Not available.",
        "no-sunrise" => "The Sun does not rise or set here on this day, so sunrise-based values do not exist.",
        _ => FieldReason(code)
    };

    private static string ChartReason(string? code) => code switch
    {
        KundaliUnsupportedReasons.BirthTimeUnknown => "A birth time is needed to calculate this chart.",
        KundaliUnsupportedReasons.BirthTimeApproximate =>
            "The birth time is only approximate, so this chart would be imprecise.",
        KundaliUnsupportedReasons.ProvisionalDivisional => "This divisional chart is provisional.",
        _ => "This chart is not available yet."
    };

    private static string Sentence(string text) => char.ToUpperInvariant(text[0]) + text[1..] + ".";

    private static string Dignity(string code) => code switch
    {
        "Own" => "Own sign", "Friendly" => "Friendly sign", "Neutral" => "Neutral sign", "Enemy" => "Enemy sign",
        "Exalted" or "Moolatrikona" or "Debilitated" => code,
        _ => NotAvailable
    };

    private static string Motion(bool? retrograde) => retrograde switch
    {
        true => "Retrograde", false => "Direct", null => NotAvailable
    };

    private static string DashaLevel(string level) => level.ToLowerInvariant() switch
    {
        "antara" => "Antardasha", "pratyantar" => "Pratyantardasha", _ => Humanize(level)
    };

    private static string SadeSatiPhase(string phase) => phase.ToLowerInvariant() switch
    {
        "rising" => "Rising (first phase)", "peak" => "Peak (second phase)", "setting" => "Setting (third phase)",
        _ => Humanize(phase)
    };

    private static string Avastha(string code) => Humanize(code) + code.ToLowerInvariant() switch
    {
        "bala" => " (infant)", "kumara" => " (youthful)", "yuva" => " (adolescent)", "vriddha" => " (old)",
        "mrita" => " (dead)", "jagrat" => " (awake)", "swapna" => " (dreaming)", "sushupti" => " (asleep)",
        "deepta" => " (exalted)", "swastha" => " (own sign)", "pramudita" => " (great friend)",
        "santa" => " (friend)", "deena" => " (neutral)", "khala" => " (enemy)", "vikala" => " (with a malefic)",
        "kopa" => " (combust)", _ => ""
    };

    private static string KarakaScheme(string scheme) => scheme switch
    {
        "bphs-7" => "Seven karakas (Sun to Saturn)",
        "bphs-8" => "Eight karakas (with Rahu)",
        _ => Humanize(scheme)
    };

    private static string KarakaRole(string role) =>
        role.EndsWith("karaka", StringComparison.OrdinalIgnoreCase) ? Humanize(role) : Humanize(role) + "karaka";

    private static string Code(string code) =>
        new(code.Where(char.IsAsciiLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private static string Ephemeris(KundaliOverviewConventions conventions)
    {
        var name = Code(conventions.EphemerisProvider) switch
        {
            "analytical" => "the analytical ephemeris",
            "spice" => "the SPICE ephemeris",
            "compare" => "the analytical and SPICE ephemerides (comparison)",
            "swisseph" => "Swiss Ephemeris",
            _ => conventions.EphemerisProvider
        };
        return Code(conventions.EphemerisVersion) == Code(conventions.EphemerisProvider)
            ? name : $"{name} {conventions.EphemerisVersion}";
    }

    private static string Ayanamsa(string code) => Code(code) switch
    {
        "lahiri" => "Lahiri", "raman" => "Raman", "krishnamurti" => "Krishnamurti (KP)",
        "truechitra" => "True Chitra", _ => code
    };

    private static string HouseSystem(string code) => Code(code) switch
    {
        "wholesign" => "whole-sign", "equal" => "equal", "placidus" => "Placidus", "sripati" => "Sripati",
        "koch" => "Koch", _ => code
    };

    private static string AnnualPath(string path) => path.Split('/')[^1] switch
    {
        "ascendant" => "Annual ascendant", "muntha" => "Muntha", "year-lord" => "Lord of the year",
        "instant-utc" => "Solar return (UTC)", "completed-years" => "Completed years", "ayanamsa" => "Ayanamsa",
        var name when GrahaOrder.FirstOrDefault(graha => string.Equals(graha, name,
            StringComparison.OrdinalIgnoreCase)) is { } graha => $"{graha} at the return",
        var name => Humanize(name)
    };

    private static string? LagnaCaption(string? sign) =>
        sign is null ? null : $"Lagna (ascendant) in {sign}; houses are counted from it.";

    internal static string VargaTitle(KundaliChartsSection varga) => $"D{Int(varga.Divisional)} {varga.Method}";

    private static string? VargaArea(int divisional) => divisional switch
    {
        1 => "Body and life as a whole", 2 => "Wealth", 3 => "Siblings and courage",
        4 => "Fortune, home and property", 7 => "Children", 9 => "Spouse and dharma", 10 => "Career and status",
        12 => "Parents", 16 => "Vehicles and comforts", 20 => "Spiritual practice", 24 => "Learning and education",
        27 => "Strengths and weaknesses", 30 => "Misfortunes and difficulties",
        40 => "Auspicious and inauspicious effects (maternal line)",
        45 => "Character and conduct (paternal line)", 60 => "Past karma; all matters", _ => null
    };

    // ----------------------------------------------------------------------------------------------- helpers

    /// <summary>The page refuses to draw a chart whose positions are missing or not validated; so does the report.</summary>
    private static bool Drawable(KundaliChartsSection chart) =>
        chart.Precision.Status is "validated" or "provisional"
        && chart.Houses.Any(house => house.Placements.Count > 0);

    private static string NotDrawn(KundaliChartsSection chart) =>
        "This chart cannot be drawn yet, because its planetary positions have not been calculated."
        + (chart.Precision.Status == "unvalidated-reference" ? " These positions have not been validated yet." : "")
        + (chart.Precision.Reason is { } reason ? " " + ChartReason(reason) : "");

    private static void AddChart(List<KundaliReportChart> charts, List<KundaliReportBlock> notes, string title,
        KundaliChartsSection chart, bool degrees, KundaliPlanetsSection? planets, string? subtitle = null)
    {
        if (!Drawable(chart))
        {
            notes.Add(new KundaliReportParagraph($"{title}: {NotDrawn(chart)}"));
            return;
        }

        var caption = string.Join(" \u00B7 ", new[]
        {
            subtitle, chart.Precision.Status == "provisional" ? ChartReason(chart.Precision.Reason) : null,
            LagnaCaption(chart.AscendantSign)
        }.OfType<string>());
        charts.Add(new KundaliReportChart(title, Labels(chart.Houses, degrees, planets), chart.AscendantSign)
        {
            Caption = caption.Length > 0 ? caption : null
        });
    }

    private static KundaliReportChart SignChart(string title, KundaliSignChart chart) =>
        new(title, Labels(chart.Houses), chart.AscendantSign) { Caption = LagnaCaption(chart.AscendantSign) };

    /// <summary>A chart whose first house is the Karakamsa, which must not be labelled as the ascendant.</summary>
    private static KundaliReportChart FromKarakamsa(string title, KundaliSignChart chart) =>
        SignChart(title, chart) with
        {
            Marker = "Karakamsa",
            Caption = chart.AscendantSign is { } sign ? $"Karakamsa in {sign}; houses are counted from it." : null
        };

    private static IReadOnlyDictionary<string, IReadOnlyList<KundaliReportChartLabel>> Labels(
        IEnumerable<KundaliChartHouse> houses, bool degrees = false, KundaliPlanetsSection? planets = null)
    {
        string Note(KundaliChartPlacement placement)
        {
            var planet = planets?.Planets.FirstOrDefault(p => p.Planet == placement.Planet);
            return (degrees ? Int((int)Math.Floor(placement.DegreeWithinSign)) : "")
                + (planet?.Retrograde == true ? "R" : "") + (planet?.Combust == true ? "C" : "");
        }

        return houses.GroupBy(house => house.Sign, StringComparer.Ordinal).ToDictionary(sign => sign.Key,
            sign => (IReadOnlyList<KundaliReportChartLabel>)sign.SelectMany(house => house.Placements)
                .Select(placement => new KundaliReportChartLabel(Abbreviate(placement.Planet), Note(placement)))
                .ToArray(), StringComparer.Ordinal);
    }

    private static string Abbreviate(string graha) => GrahaShort.TryGetValue(graha, out var shortName) ? shortName
        : graha.Length <= 3 ? graha : graha[..3];

    private static string ShortSign(string? sign)
    {
        var index = sign is null ? -1 : KundaliSigns.All.ToList().IndexOf(sign);
        return index < 0 ? sign ?? None : SignShort[index];
    }

    /// <summary>The planets in the page's order, Sun to Ketu; any other name after them.</summary>
    private static IReadOnlyList<string> InOrder(IEnumerable<string> names) =>
        names.Distinct(StringComparer.Ordinal).OrderBy(name => Array.IndexOf(GrahaOrder, name) is var index and >= 0
            ? index : GrahaOrder.Length).ToArray();

    private static string Names(IReadOnlyList<string> grahas) => grahas.Count > 0 ? string.Join(", ", grahas) : None;

    private static string Numbers(IReadOnlyList<int> values) =>
        values.Count > 0 ? string.Join(", ", values.Select(Int)) : None;

    private static IReadOnlyList<string> Row(params string[] cells) => cells;

    private static KundaliReportFact? Fact(string label, string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : new KundaliReportFact(label, value);

    /// <summary>A fact the page always lists, saying so when it has no value.</summary>
    private static KundaliReportFact Stated(string label, string? value) =>
        new(label, string.IsNullOrWhiteSpace(value) ? NotAvailable : value);

    private static IReadOnlyList<KundaliReportFact> Present(params KundaliReportFact?[] facts) =>
        facts.OfType<KundaliReportFact>().ToArray();

    private static string BirthTime(KundaliBirthDetails birth) => birth.BirthTimeMode switch
    {
        KundaliBirthTimeMode.Exact when birth.BirthTime is { } time => Clock(time),
        KundaliBirthTimeMode.Approximate when birth.BirthTimeFrom is { } from && birth.BirthTimeTo is { } to =>
            $"Approximate: {Clock(from)} to {Clock(to)}",
        _ => "Not recorded"
    };

    private static string Clock(TimeOnly time) =>
        time.ToString(time.Second == 0 ? "HH:mm" : "HH:mm:ss", CultureInfo.InvariantCulture);

    private static string Coordinate(decimal value, string positive, string negative) =>
        Dms((double)Math.Abs(value)) + " " + (value >= 0 ? positive : negative);

    private static string Offset(int minutes) => string.Create(CultureInfo.InvariantCulture,
        $"UTC{(minutes < 0 ? "-" : "+")}{Math.Abs(minutes) / 60:00}:{Math.Abs(minutes) % 60:00}");

    private static string SignedMinutes(double minutes)
    {
        var seconds = (int)Math.Round(Math.Abs(minutes) * 60);
        return string.Create(CultureInfo.InvariantCulture,
            $"{(minutes < 0 ? "-" : "+")}{seconds / 60} min {seconds % 60:00} s");
    }

    private static string Duration(double minutes)
    {
        var whole = (int)Math.Round(minutes);
        return string.Create(CultureInfo.InvariantCulture, $"{whole / 60} h {whole % 60} min");
    }

    private static string Arc(int seconds) => string.Create(CultureInfo.InvariantCulture,
        $"{seconds / 3600}\u00B0{seconds / 60 % 60:00}\u2032{seconds % 60:00}\u2033");

    /// <summary>Degrees, minutes and seconds, rounded to the second.</summary>
    internal static string Dms(double degrees) => Arc((int)Math.Round(Math.Abs(degrees) * 3600));

    /// <summary>Degrees, minutes and seconds, never rounded up into the next sign.</summary>
    private static string DmsFloor(double degrees) => Arc((int)Math.Floor((degrees * 3600) + 1e-6));

    private static string Hms(double degrees)
    {
        var seconds = (int)Math.Round(degrees / 15 * 3600) % 86400;
        return string.Create(CultureInfo.InvariantCulture,
            $"{seconds / 3600}h {seconds / 60 % 60:00}m {seconds % 60:00}s");
    }

    /// <summary>The position inside its sign, "12°34′", from a longitude or a degree within the sign.</summary>
    internal static string DegreeInSign(double longitude)
    {
        var minutes = (int)Math.Floor(((((longitude % 30) + 30) % 30) * 60) + 1e-6);
        return string.Create(CultureInfo.InvariantCulture, $"{minutes / 60}\u00B0{minutes % 60:00}\u2032");
    }

    /// <summary>A sidereal longitude as sign and arc, rounded to the second as the annual chart response does.</summary>
    private static string SignAndDegree(double longitude, string? sign = null)
    {
        var normalised = ((longitude % 360) + 360) % 360;
        var seconds = Math.Min((int)Math.Round(normalised % 30 * 3600), (30 * 3600) - 1);
        return $"{sign ?? KundaliSigns.NameOf((int)(normalised / 30) % 12)} {Arc(seconds)}";
    }

    private static string Int(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Number(double value, string format) => value.ToString(format, CultureInfo.InvariantCulture);

    private static TimeZoneInfo Zone(string? timezoneId)
    {
        if (string.IsNullOrWhiteSpace(timezoneId)) return TimeZoneInfo.Utc;
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timezoneId);
        }
        catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    private static string In(DateTimeOffset instant, string? timezoneId, string format) =>
        TimeZoneInfo.ConvertTime(instant, Zone(timezoneId)).ToString(format, CultureInfo.InvariantCulture);

    private static string Date(DateTimeOffset instant, string? timezoneId) => In(instant, timezoneId, "MMM d, yyyy");

    private static string DateAndTime(DateTimeOffset instant, string? timezoneId) =>
        In(instant, timezoneId, "MMM d, yyyy, h:mm tt");

    private static string? Time(DateTimeOffset? instant, string? timezoneId) =>
        instant is { } value ? In(value, timezoneId, "h:mm tt") : null;

    /// <summary>A code such as <c>own-sign</c> or <c>OwnSign</c> as words: "Own sign".</summary>
    internal static string Humanize(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return "";
        var spaced = string.Join(' ', KundaliReportSectionFormatter.Humanize(code.Replace('-', ' ').Replace('_', ' '))
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return spaced.Length == 0 ? spaced : char.ToUpperInvariant(spaced[0]) + spaced[1..];
    }
}
