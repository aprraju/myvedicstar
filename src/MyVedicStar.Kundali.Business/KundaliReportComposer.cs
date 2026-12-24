using System.Globalization;
using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Business;

/// <summary>
/// Turns the Kundali section records into report chapters: tables for tabular data, South Indian charts for sign
/// charts, label and value pairs for facts. Pure: it formats what the section reads returned and computes nothing.
/// </summary>
/// <remarks>
/// A record this class has no layout for falls back to <see cref="KundaliReportSectionFormatter"/>, so a section never
/// disappears from the document because its shape is new.
/// </remarks>
internal static class KundaliReportComposer
{
    private static readonly string[] SignShort =
        ["Ar", "Ta", "Ge", "Cn", "Le", "Vi", "Li", "Sc", "Sg", "Cp", "Aq", "Pi"];

    private static readonly IReadOnlyDictionary<string, string> GrahaShort =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Sun"] = "Su", ["Moon"] = "Mo", ["Mars"] = "Ma", ["Mercury"] = "Me", ["Jupiter"] = "Ju",
            ["Venus"] = "Ve", ["Saturn"] = "Sa", ["Rahu"] = "Ra", ["Ketu"] = "Ke", ["Ascendant"] = "Asc",
            ["Lagna"] = "Asc", ["Uranus"] = "Ur", ["Neptune"] = "Ne", ["Pluto"] = "Pl",
        };

    // ------------------------------------------------------------------------------------------- birth details

    /// <summary>Birth details, the Panchang at birth, the astrological summary and the Avakhada chakra.</summary>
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

        if (basic is not null)
        {
            birth.Add(new KundaliReportFacts(Present(
                Fact("Weekday", basic.Birth.CivilWeekday),
                Fact("Birth instant (UTC)", basic.Birth.Utc?.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)),
                Fact("Zone offset", basic.Birth.ZoneOffsetMinutes is { } offset ? Offset(offset) : null),
                Fact("Local mean time", basic.Birth.LocalMeanTime?.ToString("HH:mm:ss", CultureInfo.InvariantCulture)))));
            if (basic.Panchang is { } p)
            {
                birth.Add(new KundaliReportSubheading("Panchang at birth"));
                birth.Add(new KundaliReportFacts(Present(
                    Fact("Tithi", $"{p.Tithi} ({p.Paksha})"),
                    Fact("Yoga", p.Yoga),
                    Fact("Karana", p.Karana),
                    Fact("Vara", p.Vara),
                    Fact("Sunrise", Time(p.Sunrise, tz)),
                    Fact("Sunset", Time(p.Sunset, tz)),
                    Fact("Day length", p.DayDurationMinutes is { } day ? Duration(day) : null),
                    Fact("Ishtkaal", p.IshtkaalGhati is { } ghati
                        ? string.Create(CultureInfo.InvariantCulture, $"{ghati} ghati {p.IshtkaalPala ?? 0} pala")
                        : null))));
            }

            if (basic.Astronomy is { } a)
            {
                birth.Add(new KundaliReportSubheading("Astronomical values"));
                birth.Add(new KundaliReportFacts(Present(
                    Fact("Ayanamsa", $"{a.Ayanamsa} {Dms(a.AyanamsaDegrees)}"),
                    Fact("Julian day (UT)", a.JulianDayUt.ToString("0.00000", CultureInfo.InvariantCulture)),
                    Fact("Obliquity", Dms(a.TrueObliquityDegrees)),
                    Fact("Local sidereal time", Dms(a.LocalSiderealTimeDegrees)))));
            }

            AddNotes(birth, basic.Unsupported);
        }

        if (birth.Count > 0) yield return new KundaliReportChapter("Birth details", birth);

        if (overview is not null)
        {
            var summary = new List<KundaliReportBlock>
            {
                new KundaliReportFacts(Present(
                    Fact("Lagna", overview.Ascendant is { } asc
                        ? $"{asc.Sign} {DegreeInSign(asc.DegreeWithinSign)} ({asc.Nakshatra})"
                        : null),
                    Fact("Moon sign (Rashi)", overview.MoonSign),
                    Fact("Sun sign", overview.SunSign),
                    Fact("Current mahadasha", overview.CurrentDasha is { } dasha
                        ? $"{dasha.Lord} until {Date(dasha.EndUtc, tz)}"
                        : null),
                    Fact("Ayanamsa", overview.Conventions.Ayanamsa),
                    Fact("House system", overview.Conventions.HouseSystem),
                    Fact("Nodes", overview.Conventions.NodeType),
                    Fact("Zodiac", overview.Conventions.Zodiac)))
            };
            if (overview.KeyPlacements.Count > 0)
            {
                summary.Add(new KundaliReportTable(["Graha", "Sign", "House", "Retrograde"],
                    overview.KeyPlacements.Select(p => Row(p.Graha, p.Sign, Int(p.House), p.Retrograde ? "yes" : ""))
                        .ToArray()));
            }

            AddNotes(summary, overview.Unsupported);
            yield return new KundaliReportChapter("Astrological summary", summary);
        }

        if (avakhada is not null)
        {
            var blocks = new List<KundaliReportBlock>();
            if (avakhada.Avakhada is { } v)
            {
                blocks.Add(new KundaliReportFacts(Present(
                    Fact("Varna", v.Varna), Fact("Vashya", v.Vashya), Fact("Yoni", v.Yoni), Fact("Gana", v.Gana),
                    Fact("Nadi", v.Nadi), Fact("Tatva", v.Tatva), Fact("Rashi", v.MoonSign),
                    Fact("Rashi lord", v.MoonSignLord), Fact("Nakshatra", $"{v.Nakshatra} pada {v.NakshatraPada}"),
                    Fact("Nakshatra lord", v.NakshatraLord), Fact("Lagna", v.Lagna), Fact("Lagna lord", v.LagnaLord),
                    Fact("Sun sign (sidereal)", v.SunSignSidereal), Fact("Sun sign (tropical)", v.SunSignTropical),
                    Fact("Paya", v.Paya?.Value), Fact("Paya (by nakshatra)", v.PayaByNakshatra.Value),
                    Fact("Yunja", v.Yunja.Value),
                    Fact("Name syllable", v.Namakshar.Syllable))));
                var f = v.FavourablePoints;
                blocks.Add(new KundaliReportSubheading("Favourable points"));
                blocks.Add(new KundaliReportFacts(Present(
                    Fact("Lord", f.Lord), Fact("Weekday", f.Weekday), Fact("Number", Int(f.Number)),
                    Fact("Colour", f.Colour), Fact("Gem", f.Gem), Fact("Direction", f.Direction),
                    Fact("Deity", f.Deity))));
                var g = v.Ghatak;
                blocks.Add(new KundaliReportSubheading("Ghatak (unfavourable)"));
                blocks.Add(new KundaliReportFacts(Present(
                    Fact("Month", g.Month), Fact("Tithi", $"{g.TithiGroup} ({Houses(g.Tithis)})"),
                    Fact("Weekday", g.Weekday), Fact("Nakshatra", g.Nakshatra), Fact("Yoga", g.Yoga),
                    Fact("Karana", g.Karana), Fact("Prahar", Int(g.Prahar)),
                    Fact("Moon sign (male)", g.MoonSignMale), Fact("Moon sign (female)", g.MoonSignFemale),
                    Fact("Lagna (same sex)", g.LagnaSameSex), Fact("Lagna (opposite sex)", g.LagnaOppositeSex))));
            }

            AddNotes(blocks, avakhada.Unsupported);
            if (blocks.Count > 0) yield return new KundaliReportChapter("Avakhada chakra", blocks);
        }
    }

    // ------------------------------------------------------------------------------------------------- charts

    /// <summary>The Lagna and Navamsa charts drawn side by side, the Rashi chart with the degree of each graha.</summary>
    public static KundaliReportChapter? MainCharts(IReadOnlyList<KundaliChartsSection> charts)
    {
        if (charts.Count == 0) return null;
        var blocks = new List<KundaliReportBlock>
        {
            new KundaliReportCharts(charts.Select(chart => Chart(VargaTitle(chart.Divisional), chart,
                // A placement carries its natal degree, which is only the degree in the Rashi chart itself.
                degrees: chart.Divisional == 1))
                .ToArray()),
        };
        foreach (var chart in charts.Where(chart => chart.Precision.Status != "validated"))
            blocks.Add(new KundaliReportParagraph(
                $"{VargaTitle(chart.Divisional)}: {Humanize(chart.Precision.Status)}"
                + (chart.Precision.Reason is { } reason ? $" ({Humanize(reason)})." : "."), Muted: true));
        return new KundaliReportChapter("Lagna and Navamsa charts", blocks);
    }

    /// <summary>Every divisional chart: a sign table for all grahas, then each chart drawn.</summary>
    public static KundaliReportChapter? Divisional(KundaliVargasSection? vargas)
    {
        if (vargas is null || vargas.Vargas.Count == 0) return null;
        var grahas = vargas.Vargas.SelectMany(varga => varga.Houses.SelectMany(house => house.Placements))
            .Select(placement => placement.Planet).Distinct(StringComparer.Ordinal).ToArray();
        var header = new List<string> { "Graha" };
        header.AddRange(vargas.Vargas.Select(varga => "D" + Int(varga.Divisional)));
        var rows = new List<IReadOnlyList<string>>
        {
            new[] { "Lagna" }.Concat(vargas.Vargas.Select(varga => ShortSign(varga.AscendantSign))).ToArray()
        };
        rows.AddRange(grahas.Select(graha => new[] { graha }.Concat(vargas.Vargas.Select(varga =>
            ShortSign(varga.Houses.SelectMany(house => house.Placements)
                .FirstOrDefault(placement => placement.Planet == graha)?.Sign))).ToArray()));

        var widths = new List<float> { 2.2f };
        widths.AddRange(vargas.Vargas.Select(_ => 1f));
        return new KundaliReportChapter("Divisional charts (Shodashvarga)",
        [
            new KundaliReportParagraph("The sign each graha occupies in every divisional chart. Signs are abbreviated "
                + "Ar Ta Ge Cn Le Vi Li Sc Sg Cp Aq Pi."),
            new KundaliReportTable(header, rows, widths),
            new KundaliReportCharts(vargas.Vargas.Select(varga =>
                Chart(VargaTitle(varga.Divisional), varga, degrees: false)).ToArray()),
        ]);
    }

    /// <summary>The Bhava Chalit: each bhava's start, middle and end, and the grahas inside it.</summary>
    public static KundaliReportChapter? Bhavas(KundaliBhavasSection? bhavas)
    {
        if (bhavas is null || bhavas.Bhavas.Count == 0) return null;
        var blocks = new List<KundaliReportBlock>
        {
            new KundaliReportParagraph($"House system: {Humanize(bhavas.HouseSystem)}."),
            new KundaliReportTable(["Bhava", "Begins", "Middle", "Ends", "Grahas"],
                bhavas.Bhavas.Select(bhava => Row(Int(bhava.Number), Position(bhava.StartLongitude),
                    Position(bhava.MidLongitude), Position(bhava.EndLongitude), Grahas(bhava.Planets))).ToArray(),
                [0.8f, 1.6f, 1.6f, 1.6f, 3f]),
            new KundaliReportCharts([new KundaliReportChart("Bhava Chalit",
                Signs(bhavas.Bhavas.Select(bhava => (KundaliSigns.All.Contains(bhava.MidSign) ? bhava.MidSign : "",
                    bhava.Planets.Select(Abbreviate)))), bhavas.Bhavas.FirstOrDefault()?.MidSign)]),
        };
        if (bhavas.Aspects is { Rows.Count: > 0 } aspects)
        {
            blocks.Add(new KundaliReportSubheading("Aspects on the bhava middles (virupas)"));
            var header = new List<string> { "Graha" };
            header.AddRange(Enumerable.Range(1, 12).Select(house => Int(house)));
            blocks.Add(new KundaliReportTable(header, aspects.Rows.Select(row =>
                (IReadOnlyList<string>)new[] { row.Planet }.Concat(row.Virupas.Select(v => Number(v, "0"))).ToArray())
                .ToArray(), [2f, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1]));
        }

        AddNotes(blocks, bhavas.Unsupported);
        return new KundaliReportChapter("Bhava Chalit", blocks);
    }

    /// <summary>KP: cusps and planets with their four lords, and the significators.</summary>
    public static KundaliReportChapter? Kp(KundaliKpSection? kp)
    {
        if (kp is null || (kp.Cusps.Count == 0 && kp.Planets.Count == 0)) return null;
        var blocks = new List<KundaliReportBlock>
        {
            new KundaliReportParagraph(string.Create(CultureInfo.InvariantCulture,
                $"Ayanamsa: {kp.Ayanamsa}{(kp.AyanamsaDegrees is { } degrees ? " " + Dms(degrees) : string.Empty)}. "
                + $"Houses: {Humanize(kp.HouseSystem)}. Nodes: {Humanize(kp.NodeConvention)}.")),
            new KundaliReportSubheading("House cusps"),
            new KundaliReportTable(["Cusp", "Position", "Nakshatra", "Sign lord", "Star lord", "Sub lord", "Sub-sub"],
                kp.Cusps.Select(cusp => Row(Int(cusp.House), Position(cusp.Longitude),
                    $"{cusp.Nakshatra} {cusp.Pada}", cusp.Lords.SignLord, cusp.Lords.StarLord, cusp.Lords.SubLord,
                    cusp.Lords.SubSubLord)).ToArray(), [0.7f, 1.5f, 1.7f, 1.1f, 1.1f, 1.1f, 1.1f]),
            new KundaliReportSubheading("Planets"),
            new KundaliReportTable(
                ["Planet", "Position", "Nakshatra", "House", "Sign lord", "Star lord", "Sub lord", "Sub-sub"],
                kp.Planets.Select(planet => Row(planet.Planet + (planet.Retrograde == true ? " (R)" : ""),
                    Position(planet.Longitude), $"{planet.Nakshatra} {planet.Pada}", Int(planet.House),
                    planet.Lords.SignLord, planet.Lords.StarLord, planet.Lords.SubLord, planet.Lords.SubSubLord))
                    .ToArray(), [1.2f, 1.5f, 1.7f, 0.7f, 1.1f, 1.1f, 1.1f, 1.1f]),
        };
        if (kp.HouseSignificators.Count > 0)
        {
            blocks.Add(new KundaliReportSubheading("House significators"));
            blocks.Add(new KundaliReportTable(
                ["House", "In the star of occupants", "Occupants", "In the star of owners", "Owners"],
                kp.HouseSignificators.Select(house => Row(Int(house.House), Grahas(house.OccupantsStar),
                    Grahas(house.Occupants), Grahas(house.OwnersStar), Grahas(house.Owners))).ToArray(),
                [0.7f, 2f, 1.5f, 2f, 1.5f]));
        }

        if (kp.PlanetSignificators.Count > 0)
        {
            blocks.Add(new KundaliReportSubheading("Planet significators (houses)"));
            blocks.Add(new KundaliReportTable(
                ["Planet", "Star lord", "Star lord occupies", "Occupies", "Star lord owns", "Owns"],
                kp.PlanetSignificators.Select(planet => Row(planet.Planet, planet.StarLord,
                    Houses(planet.StarLordOccupies), Houses(planet.Occupies), Houses(planet.StarLordOwns),
                    Houses(planet.Owns))).ToArray()));
        }

        AddNotes(blocks, kp.Unsupported);
        return new KundaliReportChapter("KP system", blocks);
    }

    /// <summary>Jaimini: karakas, Karakamsa and Swamsa, Arudha padas, and the upagrahas.</summary>
    public static KundaliReportChapter? Jaimini(KundaliKarakasSection? karakas, KundaliJaiminiSection? jaimini,
        KundaliUpagrahasSection? upagrahas)
    {
        var blocks = new List<KundaliReportBlock>();
        if (jaimini is not null)
        {
            blocks.Add(new KundaliReportFacts(Present(
                Fact("Atmakaraka", jaimini.Atmakaraka is { } ak ? $"{ak.Planet} ({Dms(ak.DegreesInSign)})" : null),
                Fact("Karakamsa", jaimini.KarakamsaSign))));
        }

        if (karakas is not null && karakas.Chara.Count > 0)
        {
            blocks.Add(new KundaliReportSubheading(
                $"Chara karakas ({KarakaSchemeLabel(karakas.Scheme)})"));
            blocks.Add(new KundaliReportTable(["Karaka", "Graha", "Degrees in sign"],
                karakas.Chara.Select(k => Row(Humanize(k.Role) + "karaka", k.Graha, Dms(k.DegreesInSign))).ToArray()));
        }

        if (karakas is not null && karakas.Sthira.Count > 0)
        {
            blocks.Add(new KundaliReportSubheading("Sthira karakas"));
            blocks.Add(new KundaliReportTable(["Graha", "Signifies"],
                karakas.Sthira.Select(k => Row(k.Graha, Humanize(k.Signifies))).ToArray(), [1f, 3f]));
        }

        if (jaimini is not null)
        {
            var charts = new List<KundaliReportChart>();
            if (jaimini.KarakamsaChart is { } karakamsa) charts.Add(SignChart("Karakamsa", karakamsa));
            if (jaimini.SwamsaChart is { } swamsa) charts.Add(SignChart("Swamsa", swamsa));
            if (jaimini.ArudhaChart is { } arudha) charts.Add(SignChart("Arudha padas", arudha));
            if (charts.Count > 0) blocks.Add(new KundaliReportCharts(charts));
            if (jaimini.ArudhaPadas.Count > 0)
            {
                blocks.Add(new KundaliReportSubheading("Arudha padas"));
                blocks.Add(new KundaliReportTable(["Pada", "House", "Sign", "Lord"],
                    jaimini.ArudhaPadas.Select(pada => Row(pada.Pada, Int(pada.House), pada.Sign, pada.Lord))
                        .ToArray()));
            }

            AddNotes(blocks, jaimini.Unsupported);
        }

        if (upagrahas is not null && upagrahas.Upagrahas.Count > 0)
        {
            blocks.Add(new KundaliReportSubheading("Upagrahas"));
            blocks.Add(new KundaliReportTable(["Upagraha", "Position", "Nakshatra"],
                upagrahas.Upagrahas.Select(u => Row(u.Name, Position(u.Longitude), $"{u.Nakshatra} {u.Pada}"))
                    .ToArray()));
            AddNotes(blocks, upagrahas.Unsupported);
        }

        return blocks.Count == 0 ? null : new KundaliReportChapter("Jaimini and special points", blocks);
    }

    // ------------------------------------------------------------------------------------------------ planets

    /// <summary>The planet table: position, nakshatra, house, lordship and dignity of every graha.</summary>
    public static KundaliReportChapter? Planets(KundaliPlanetsSection? planets)
    {
        if (planets is null || (planets.Planets.Count == 0 && planets.Ascendant is null)) return null;
        var rows = new List<IReadOnlyList<string>>();
        if (planets.Ascendant is { } asc)
            rows.Add(Row("Lagna", asc.Sign, DegreeInSign(asc.DegreeInSign), $"{asc.Nakshatra} {asc.Pada}",
                asc.NakshatraLord, asc.SignLord, "1", "", ""));
        rows.AddRange(planets.Planets.Select(planet => Row(
            planet.Planet + (planet.Retrograde == true ? " (R)" : "") + (planet.Combust == true ? " (C)" : ""),
            planet.Sign, DegreeInSign(planet.DegreeInSign),
            planet.Nakshatra is null ? "" : $"{planet.Nakshatra} {planet.Pada}",
            planet.NakshatraLord ?? "", planet.SignLord ?? "", planet.House is { } house ? Int(house) : "",
            planet.LordOfHouses is { Count: > 0 } lord ? Houses(lord) : "", Humanize(planet.Dignity))));

        var blocks = new List<KundaliReportBlock>
        {
            new KundaliReportTable(
                ["Graha", "Sign", "Degree", "Nakshatra", "Star lord", "Sign lord", "House", "Lord of", "Dignity"],
                rows, [1.5f, 1.05f, 0.95f, 1.6f, 0.95f, 0.95f, 0.75f, 0.85f, 1.3f]),
            new KundaliReportParagraph("(R) retrograde, (C) combust.", Muted: true),
        };
        var aspects = planets.Planets.Where(planet => planet.Aspects.Count > 0).ToArray();
        if (aspects.Length > 0)
        {
            blocks.Add(new KundaliReportSubheading("Aspects (drishti)"));
            blocks.Add(new KundaliReportTable(["Graha", "Aspects"], aspects.Select(planet => Row(planet.Planet,
                string.Join(", ", planet.Aspects.Select(aspect => $"{aspect.To} ({Humanize(aspect.Type)})"))))
                .ToArray(), [1f, 5f]));
        }

        AddNotes(blocks, planets.Unsupported);
        return new KundaliReportChapter("Planetary positions", blocks);
    }

    /// <summary>The compound (fivefold) relationship of every graha to every other, as a matrix.</summary>
    public static KundaliReportChapter? Friendship(KundaliFriendshipSection? friendship)
    {
        if (friendship is null || friendship.Relations.Count == 0) return null;
        var header = new List<string> { "From \\ To" };
        header.AddRange(friendship.Grahas.Select(Abbreviate));
        var rows = friendship.Grahas.Select(from => (IReadOnlyList<string>)new[] { from }.Concat(
            friendship.Grahas.Select(to => from == to
                ? "-"
                : friendship.Relations.FirstOrDefault(r => r.From == from && r.To == to) is { } relation
                    ? Humanize(relation.Compound ?? relation.Natural)
                    : "")).ToArray()).ToArray();
        var widths = new List<float> { 1.3f };
        widths.AddRange(friendship.Grahas.Select(_ => 1.2f));
        var blocks = new List<KundaliReportBlock>
        {
            new KundaliReportParagraph("Compound relationship (natural and temporal combined) of the graha in each "
                + "row towards the graha in each column."),
            new KundaliReportTable(header, rows, widths),
        };
        AddNotes(blocks, friendship.Unsupported);
        return new KundaliReportChapter("Planetary relationships", blocks);
    }

    /// <summary>The Baladi, Jagradadi and Deeptadi avasthas.</summary>
    public static KundaliReportChapter? Avasthas(KundaliAvasthasSection? avasthas)
    {
        if (avasthas is null || avasthas.Grahas.Count == 0) return null;
        var blocks = new List<KundaliReportBlock>
        {
            new KundaliReportTable(["Graha", "Baladi", "Jagradadi", "Deeptadi", "Also"],
                avasthas.Grahas.Select(g => Row(g.Graha, Humanize(g.Baladi), Humanize(g.Jagradadi),
                    Humanize(g.Deeptadi), string.Join(", ", g.DeeptadiOverlays.Select(Humanize)))).ToArray()),
        };
        AddNotes(blocks, avasthas.Unsupported);
        return new KundaliReportChapter("Avasthas", blocks);
    }

    // ------------------------------------------------------------------------------------------------- dashas

    /// <summary>The Vimshottari mahadashas, the running period, and the antardashas of every mahadasha.</summary>
    public static KundaliReportChapter? Dashas(KundaliDashaTimeline? timeline,
        IReadOnlyList<KundaliDashaPeriods> antardashas)
    {
        if (timeline is null || timeline.Mahadashas.Count == 0) return null;
        var tz = timeline.DisplayTimezone;
        var blocks = new List<KundaliReportBlock>();
        if (timeline.PeriodPath.Count > 0)
        {
            blocks.Add(new KundaliReportFacts(timeline.PeriodPath.Select(period => new KundaliReportFact(
                "Running " + Humanize(period.Level), $"{period.Lord}, until {Date(period.EndUtc, tz)}")).ToArray()));
        }

        blocks.Add(new KundaliReportSubheading("Mahadashas"));
        blocks.Add(new KundaliReportTable(["Mahadasha", "Begins", "Ends", "Length"],
            timeline.Mahadashas.Select(dasha => Row(dasha.Lord, Date(dasha.StartUtc, tz), Date(dasha.EndUtc, tz),
                Years(dasha.EndUtc - dasha.StartUtc))).ToArray()));

        foreach (var periods in antardashas.Where(periods => periods.Periods.Count > 0 && periods.Chain.Count > 0))
        {
            blocks.Add(new KundaliReportSubheading($"{periods.Chain[^1].Lord} mahadasha: antardashas"));
            blocks.Add(new KundaliReportTable(["Antardasha", "Begins", "Ends"],
                periods.Periods.Select(dasha => Row($"{periods.Chain[^1].Lord} - {dasha.Lord}",
                    Date(dasha.StartUtc, tz), Date(dasha.EndUtc, tz))).ToArray()));
        }

        AddNotes(blocks, timeline.Unsupported);
        return new KundaliReportChapter($"{Humanize(timeline.System)} dasha", blocks);
    }

    // ---------------------------------------------------------------------------------------------- strength

    /// <summary>Shadbala per graha and Bhava Bala per house.</summary>
    public static IEnumerable<KundaliReportChapter> Bala(KundaliBalaSection? bala)
    {
        if (bala is null) yield break;
        if (bala.Shadbala.Count > 0)
        {
            var components = bala.Shadbala.SelectMany(planet => planet.Components.Keys)
                .Distinct(StringComparer.Ordinal).ToArray();
            var header = new List<string> { "Graha" };
            header.AddRange(components.Select(Humanize));
            header.AddRange(["Total", "Required", "Ratio", "Rank"]);
            var rows = bala.Shadbala.Select(planet => (IReadOnlyList<string>)new[] { planet.Planet }
                .Concat(components.Select(component =>
                    planet.Components.TryGetValue(component, out var value) ? Number(value, "0.00") : "-"))
                .Concat([Number(planet.Total, "0.00"), Optional(planet.RequiredRupas, "0.00"),
                    Optional(planet.RatioToThreshold, "0.00"), planet.Rank is { } rank ? Int(rank) : ""])
                .ToArray()).ToArray();
            var blocks = new List<KundaliReportBlock>
            {
                new KundaliReportParagraph($"Values in {Humanize(bala.Unit)}."
                    + (bala.Complete ? string.Empty : " Some components are not included, so totals are partial.")),
                new KundaliReportTable(header, rows),
            };
            var withheld = bala.Shadbala.SelectMany(planet => planet.ComponentsWithheld).Distinct().ToArray();
            if (withheld.Length > 0)
                blocks.Add(new KundaliReportParagraph("Not included: " + string.Join(", ", withheld.Select(Humanize))
                    + ".", Muted: true));
            AddNotes(blocks, bala.Unsupported);
            yield return new KundaliReportChapter("Shadbala", blocks);
        }

        if (bala.BhavaBala.Count > 0)
        {
            var components = bala.BhavaBala.SelectMany(house => house.Components.Keys)
                .Distinct(StringComparer.Ordinal).ToArray();
            var header = new List<string> { "House" };
            header.AddRange(components.Select(Humanize));
            header.AddRange(["Total", "Rank"]);
            yield return new KundaliReportChapter("Bhava Bala",
            [
                new KundaliReportTable(header, bala.BhavaBala.Select(house => (IReadOnlyList<string>)new[]
                    {
                        Int(house.House)
                    }.Concat(components.Select(component =>
                        house.Components.TryGetValue(component, out var value) ? Number(value, "0.00") : "-"))
                    .Concat([Number(house.Total, "0.00"), house.Rank is { } rank ? Int(rank) : ""]).ToArray())
                    .ToArray()),
            ]);
        }
    }

    /// <summary>Bhinnashtakavarga for each graha and the Sarvashtakavarga, sign by sign.</summary>
    public static KundaliReportChapter? Ashtakavarga(KundaliAshtakavargaSection? ashtakavarga)
    {
        if (ashtakavarga is null || (ashtakavarga.Bhinna.Count == 0 && ashtakavarga.Sarva.Count == 0)) return null;
        var header = new List<string> { "" };
        header.AddRange(SignShort);
        header.Add("Total");
        var rows = ashtakavarga.Bhinna.Select(entry => (IReadOnlyList<string>)new[] { entry.Key }
            .Concat(entry.Value.Select(Int))
            .Append(Int(ashtakavarga.Totals.PerPlanet.TryGetValue(entry.Key, out var total) ? total : entry.Value.Sum()))
            .ToArray()).ToList();
        if (ashtakavarga.Sarva.Count > 0)
            rows.Add(new[] { "Sarva" }.Concat(ashtakavarga.Sarva.Select(Int))
                .Append(Int(ashtakavarga.Totals.GrandTotal)).ToArray());
        var widths = new List<float> { 1.6f };
        widths.AddRange(Enumerable.Repeat(0.8f, 12));
        widths.Add(1f);
        var blocks = new List<KundaliReportBlock>
        {
            new KundaliReportParagraph("Bindus (benefic points) each graha contributes to each sign, and their sum "
                + "in the Sarvashtakavarga."
                + (ashtakavarga.StrongThreshold is { } strong
                    ? string.Create(CultureInfo.InvariantCulture, $" A sign with {strong} or more Sarva bindus is strong.")
                    : string.Empty)),
            new KundaliReportTable(header, rows, widths),
        };
        if (ashtakavarga.Sarva.Count == 12)
        {
            blocks.Add(new KundaliReportCharts([new KundaliReportChart("Sarvashtakavarga",
                Signs(KundaliSigns.All.Select((sign, index) => (sign,
                    (IEnumerable<string>)[Int(ashtakavarga.Sarva[index])]))), null)]));
        }

        AddNotes(blocks, ashtakavarga.Unsupported);
        return new KundaliReportChapter("Ashtakavarga", blocks);
    }

    // ----------------------------------------------------------------------------------------------- transits

    /// <summary>Where the grahas are now relative to the birth chart, Saturn and Jupiter, and Sade Sati.</summary>
    public static KundaliReportChapter? Transits(KundaliGocharSection? gochar, KundaliTransitsSection? transits)
    {
        var blocks = new List<KundaliReportBlock>();
        if (gochar is not null && gochar.Grahas.Count > 0)
        {
            blocks.Add(new KundaliReportParagraph(
                $"Positions on {Date(gochar.At, gochar.DisplayTimezone)}, counted from the natal Lagna"
                + (gochar.NatalLagnaSign is null ? "" : $" ({gochar.NatalLagnaSign})")
                + " and the natal Moon" + (gochar.NatalMoonSign is null ? "" : $" ({gochar.NatalMoonSign})") + "."));
            blocks.Add(new KundaliReportTable(
                ["Graha", "Position", "Nakshatra", "From Lagna", "From Moon", "SAV bindus"],
                gochar.Grahas.Select(g => Row(g.Graha + (g.IsRetrograde ? " (R)" : ""), Position(g.Longitude),
                    $"{g.Nakshatra} {g.Pada}", g.HouseFromLagna is { } fromLagna ? Int(fromLagna) : "",
                    Int(g.HouseFromMoon), g.SavBindus is { } sav ? Int(sav) : "")).ToArray()));
            if (gochar.Tara is not null)
            {
                blocks.Add(new KundaliReportFacts(Present(
                    Fact("Tara bala", gochar.Tara is { } t ? $"{t.Name} ({Humanize(t.Quality)})" : null))));
            }

            AddNotes(blocks, gochar.Unsupported);
        }

        if (transits is not null)
        {
            var tz = transits.Timezone;
            foreach (var graha in new[] { transits.Saturn, transits.Jupiter }.OfType<KundaliTransitGraha>())
            {
                blocks.Add(new KundaliReportSubheading($"{graha.Graha} through the signs"));
                blocks.Add(new KundaliReportTable(["Sign", "Enters", "Leaves"], graha.Windows
                    .Select(window => Row(window.Sign, Date(window.StartUtc, tz), Date(window.EndUtc, tz)))
                    .ToArray()));
            }

            if (transits.SadeSati is { } sadeSati)
            {
                blocks.Add(new KundaliReportSubheading("Sade Sati"));
                blocks.Add(new KundaliReportFacts(Present(
                    Fact("Status", sadeSati.Active ? "Running" : "Not running"),
                    Fact("Phase", Humanize(sadeSati.Phase)),
                    Fact("Moon sign", sadeSati.MoonSign),
                    Fact("Period", $"{Date(sadeSati.StartUtc, tz)} to {Date(sadeSati.EndUtc, tz)}"))));
            }

            AddNotes(blocks, transits.Unsupported);
        }

        return blocks.Count == 0 ? null : new KundaliReportChapter("Transits", blocks);
    }

    // -------------------------------------------------------------------------------------------------- yogas

    /// <summary>Yogas and doshas: what was found, what was not, and what could not be assessed.</summary>
    public static KundaliReportChapter? Yogas(KundaliYogasSection? yogas, KundaliRemediesSection? remedies)
    {
        var blocks = new List<KundaliReportBlock>();
        if (yogas is not null && yogas.Evaluated.Count + yogas.NotEvaluated.Count > 0)
        {
            if (yogas.Evaluated.Count > 0)
            {
                blocks.Add(new KundaliReportTable(["Yoga or dosha", "Kind", "Result", "Notes"],
                    yogas.Evaluated.OrderBy(y => y.Status, StringComparer.Ordinal)
                        .Select(y => Row(y.Name, Humanize(y.Scope), Humanize(y.Status),
                            string.Join("; ", y.Supporting.Concat(y.Cancellations).Take(3)))).ToArray(),
                    [2f, 1f, 1f, 4f]));
            }

            if (yogas.NotEvaluated.Count > 0)
            {
                blocks.Add(new KundaliReportSubheading("Not assessed for this chart"));
                blocks.Add(new KundaliReportTable(["Yoga or dosha", "Why"], yogas.NotEvaluated
                    .Select(y => Row(y.Name, Humanize(y.Reason ?? y.Status))).ToArray(), [2f, 4f]));
            }

            AddNotes(blocks, yogas.Unsupported);
        }

        if (remedies is not null && remedies.Items.Count > 0)
        {
            blocks.Add(new KundaliReportSubheading("Traditional remedies"));
            blocks.Add(new KundaliReportTable(["For", "Kind", "Suggestion"], remedies.Items
                .Select(r => Row(Humanize(r.FindingCode), Humanize(r.Category), r.Suggestion))
                .ToArray(), [1.5f, 1f, 5.5f]));
        }

        return blocks.Count == 0 ? null : new KundaliReportChapter("Yogas and doshas", blocks);
    }

    /// <summary>The scheme as a reader names it: by its count of karakas, never by the code's text.</summary>
    private static string KarakaSchemeLabel(string scheme) => scheme switch
    {
        "bphs-7" => "seven karakas",
        "bphs-8" => "eight karakas, with Rahu",
        _ => Humanize(scheme)
    };

    // -------------------------------------------------------------------------------------------- fallback

    /// <summary>A record with no dedicated layout, as indented lines.</summary>
    public static KundaliReportChapter? Generic(string title, object? record)
    {
        var lines = KundaliReportSectionFormatter.Format(record);
        return lines.Count == 0 ? null : new KundaliReportChapter(title, [new KundaliReportLines(lines)]);
    }

    // ----------------------------------------------------------------------------------------------- helpers

    private static KundaliReportChart Chart(string title, KundaliChartsSection chart, bool degrees) =>
        new(title, Signs(chart.Houses.Select(house => (house.Sign, house.Placements.Select(placement =>
            Abbreviate(placement.Planet) + (degrees ? " " + ((int)Math.Floor(placement.DegreeWithinSign))
                .ToString(CultureInfo.InvariantCulture) + "\u00B0" : string.Empty))))), chart.AscendantSign);

    private static KundaliReportChart SignChart(string title, KundaliSignChart chart) =>
        new(title, Signs(chart.Houses.Select(house => (house.Sign,
            house.Placements.Select(placement => Abbreviate(placement.Planet))))), chart.AscendantSign);

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> Signs(
        IEnumerable<(string Sign, IEnumerable<string> Labels)> houses)
    {
        var map = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var (sign, labels) in houses)
        {
            if (string.IsNullOrEmpty(sign)) continue;
            map[sign] = map.TryGetValue(sign, out var existing) ? existing.Concat(labels).ToArray() : labels.ToArray();
        }

        return map;
    }

    internal static string VargaTitle(int divisional) => divisional switch
    {
        1 => "Rashi (D1)", 2 => "Hora (D2)", 3 => "Drekkana (D3)", 4 => "Chaturthamsa (D4)",
        7 => "Saptamsa (D7)", 9 => "Navamsa (D9)", 10 => "Dasamsa (D10)", 12 => "Dwadasamsa (D12)",
        16 => "Shodasamsa (D16)", 20 => "Vimsamsa (D20)", 24 => "Chaturvimsamsa (D24)", 27 => "Bhamsa (D27)",
        30 => "Trimsamsa (D30)", 40 => "Khavedamsa (D40)", 45 => "Akshavedamsa (D45)", 60 => "Shashtiamsa (D60)",
        _ => "D" + Int(divisional)
    };

    private static string Abbreviate(string graha) => GrahaShort.TryGetValue(graha, out var shortName) ? shortName
        : graha.Length <= 3 ? graha : graha[..3];

    private static string ShortSign(string? sign)
    {
        if (sign is null) return "";
        var index = KundaliSigns.All.ToList().IndexOf(sign);
        return index < 0 ? sign : SignShort[index];
    }

    private static string Grahas(IEnumerable<string> grahas) => string.Join(" ", grahas.Select(Abbreviate));

    private static string Houses(IEnumerable<int> houses) => string.Join(", ", houses.Select(Int));

    private static IReadOnlyList<string> Row(params string[] cells) => cells;

    private static KundaliReportFact? Fact(string label, string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : new KundaliReportFact(label, value);

    private static IReadOnlyList<KundaliReportFact> Present(params KundaliReportFact?[] facts) =>
        facts.OfType<KundaliReportFact>().ToArray();

    /// <summary>Fields a section could not produce, stated rather than left blank.</summary>
    private static void AddNotes(List<KundaliReportBlock> blocks, IReadOnlyList<KundaliUnsupportedField> unsupported)
    {
        if (unsupported.Count == 0) return;
        blocks.Add(new KundaliReportParagraph("Not available here: " + string.Join("; ", unsupported
            .Select(field => $"{Humanize(field.Path)} ({Humanize(field.Reason)})").Distinct().Take(12)) + ".",
            Muted: true));
    }

    private static string BirthTime(KundaliBirthDetails birth) => birth.BirthTimeMode switch
    {
        KundaliBirthTimeMode.Exact when birth.BirthTime is { } time =>
            time.ToString("HH:mm", CultureInfo.InvariantCulture),
        KundaliBirthTimeMode.Approximate when birth.BirthTimeFrom is { } from && birth.BirthTimeTo is { } to =>
            $"between {from.ToString("HH:mm", CultureInfo.InvariantCulture)} and {to.ToString("HH:mm", CultureInfo.InvariantCulture)}",
        _ => "not known"
    };

    private static string Coordinate(decimal value, string positive, string negative) =>
        Dms((double)Math.Abs(value)) + " " + (value >= 0 ? positive : negative);

    private static string Offset(int minutes) => string.Create(CultureInfo.InvariantCulture,
        $"UTC{(minutes < 0 ? "-" : "+")}{Math.Abs(minutes) / 60:00}:{Math.Abs(minutes) % 60:00}");

    private static string Duration(double minutes)
    {
        var whole = (int)Math.Round(minutes);
        return string.Create(CultureInfo.InvariantCulture, $"{whole / 60} h {whole % 60} min");
    }

    /// <summary>Degrees as d°m'.</summary>
    internal static string Dms(double degrees)
    {
        var totalMinutes = (int)Math.Round(Math.Abs(degrees) * 60);
        return string.Create(CultureInfo.InvariantCulture, $"{totalMinutes / 60}\u00B0{totalMinutes % 60:00}'");
    }

    private static string DegreeInSign(decimal degrees) => Dms((double)degrees);

    /// <summary>A sidereal longitude as sign and degree, "Le 12°34'".</summary>
    internal static string Position(double longitude)
    {
        var normalised = ((longitude % 360) + 360) % 360;
        var sign = (int)Math.Floor(normalised / 30) % 12;
        return SignShort[sign] + " " + Dms(normalised - (sign * 30));
    }

    private static string Int(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Number(double value, string format) => value.ToString(format, CultureInfo.InvariantCulture);

    private static string Optional(double? value, string format) => value is { } v ? Number(v, format) : "";

    private static string Years(TimeSpan span) => string.Create(CultureInfo.InvariantCulture,
        $"{span.TotalDays / 365.2425:0.#} years");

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

    private static string Date(DateTimeOffset instant, string? timezoneId) =>
        TimeZoneInfo.ConvertTime(instant, Zone(timezoneId)).ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    private static string? Time(DateTimeOffset? instant, string? timezoneId) => instant is { } value
        ? TimeZoneInfo.ConvertTime(value, Zone(timezoneId)).ToString("HH:mm", CultureInfo.InvariantCulture)
        : null;

    /// <summary>A code such as <c>own-sign</c> or <c>OwnSign</c> as words: "Own sign".</summary>
    internal static string Humanize(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return "";
        var spaced = string.Join(' ', KundaliReportSectionFormatter.Humanize(code.Replace('-', ' ').Replace('_', ' '))
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return spaced.Length == 0 ? spaced : char.ToUpperInvariant(spaced[0]) + spaced[1..];
    }
}
