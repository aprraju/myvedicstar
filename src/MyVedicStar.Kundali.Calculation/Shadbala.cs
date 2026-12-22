namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// Shadbala: the six-fold strength of the seven classical planets (Brihat Parashara Hora Shastra ch. 27).
/// </summary>
/// <remarks>
/// <para><b>All six components are computed</b> - Sthana, Dig, Kala, Chesta, Naisargika and Drik - following BPHS
/// 27.1-25 and, where the translations leave the arithmetic open, B.V. Raman's "Graha and Bhava Balas" (the convention
/// his and V.P. Jain's published worked examples are computed in). Each component class names its verses.</para>
/// <para><b>Withholding is per chart, not per build.</b> A component is withheld only when this chart lacks its input:
/// Dig Bala and the Kendradi part of Sthana Bala need the published ascendant; Kala and Chesta Bala need an exact birth
/// moment (and Kala a sunrise at the birth latitude). Yuddha Bala (planetary war, BPHS 27.20) needs the planets'
/// ecliptic latitudes to decide the victor, which the graha port does not publish: when two of Mars-Saturn are within
/// one degree, both are reported partial with <see cref="SubParts.Yuddha"/> withheld rather than given a guessed
/// victor. A total is complete only when nothing is withheld, and the result says so per planet and per section.</para>
/// <para><b>Validated.</b> The rule set reproduces two published worked examples (B.V. Raman's chart, Bangalore 16 Oct
/// 1918, and V.P. Jain's, Delhi 13 Sep 1981) component by component within the tolerances stated in
/// <c>ShadbalaPublishedExampleTests</c>.</para>
/// </remarks>
public static class Shadbala
{
    /// <summary>Identifies the exact rule set and threshold table used. Persisted with every result.</summary>
    /// <remarks>
    /// <para>
    /// <b>Moved for a decision, not for code</b> (api#116). <c>shadbala-classical-partial-1</c> described a table nobody
    /// had confirmed. The owner has now confirmed these seven values verbatim, which is a real decision, so the version
    /// moves with it: a persisted result naming the old version was computed under an unconfirmed basis and must remain
    /// distinguishable from one computed under a confirmed basis.
    /// </para>
    /// <para>
    /// <b>Why "owner-confirmed" and not just "-2".</b> A bare sequence number makes a reader diff the tables to learn
    /// what changed and says nothing about why. The word is the fact that matters, and it survives being grepped from a
    /// cached result months later. <c>partial</c> is dropped deliberately because it now describes the wrong thing: what
    /// is partial is the <i>set of components</i> (Kala and Chesta stay withheld), not the threshold basis, and the
    /// component-level partiality is already stated per planet by <c>PlanetStrength.IsComplete</c> and
    /// <c>ComponentsWithheld</c>.
    /// </para>
    /// <para>
    /// <b>-2: the component rules changed, the thresholds did not.</b> Dig, Kala and Chesta are now computed, Sthana
    /// gained its Saptavargaja, Ojayugma, Kendradi and Drekkana parts and Drik moved from whole-sign +/-1 rupa to the
    /// classical degree-based drishti. A result cached under <c>-1</c> is a different quantity and must not be served
    /// as this one; the owner-confirmed required rupas are unchanged.
    /// </para>
    /// <para>
    /// <b>-3: Drik Bala's drishti changed, the thresholds did not.</b> Saturn's aspect 60-90 degrees ahead now follows
    /// BPHS 26.10 (60 less half the excess) instead of "+45", which reached up to 90 virupas. Drik (and Bhava Drishti
    /// Bala) change only for charts with Saturn 60-90 degrees behind a planet or bhava madhya; both published worked
    /// examples are reproduced unchanged.
    /// </para>
    /// </remarks>
    public const string RulesVersion = "shadbala-classical-owner-confirmed-3";

    /// <summary>The seven planets Shadbala scores. The nodes are not scored in the classical scheme.</summary>
    public static readonly IReadOnlyList<string> ScoredPlanets =
        ["Sun", "Moon", "Mars", "Mercury", "Jupiter", "Venus", "Saturn"];

    /// <summary>The six classical components, in the classical order.</summary>
    public static readonly IReadOnlyList<string> AllComponents =
        ["Sthana", "Dig", "Kala", "Chesta", "Naisargika", "Drik"];

    /// <summary>Components this module can produce. All six: what is withheld is decided per chart.</summary>
    public static readonly IReadOnlyList<string> SupportedComponents = AllComponents;

    /// <summary>
    /// Components no chart can obtain from this build, with a reason each. Empty: every component is implemented, and
    /// a chart that lacks an input reports its own gaps in <see cref="Result.Gaps"/>.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> WithheldComponents =
        new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Sub-parts that can be withheld while their component is still computed, making the planet partial.</summary>
    public static class SubParts
    {
        /// <summary>Kendradi (Sthana Bala): needs the ascendant.</summary>
        public const string Kendradi = "Kendradi";

        /// <summary>Yuddha (Kala Bala): needs ecliptic latitudes to decide the victor of a planetary war.</summary>
        public const string Yuddha = "Yuddha";
    }

    /// <summary>The planets that can be at war (BPHS 27.20): the five star planets, never the luminaries.</summary>
    private static readonly string[] StarPlanets = ["Mars", "Mercury", "Jupiter", "Venus", "Saturn"];

    /// <summary>Separation, in degrees, within which two star planets are at war.</summary>
    public const double WarOrbDegrees = 1.0;

    /// <summary>
    /// Where the required-rupas table stands, as data rather than a comment (api#116).
    /// </summary>
    /// <remarks>
    /// <para><b>The decision is a fact about the table, not a caveat on the code.</b> A caller that displays a ratio
    /// needs to be able to say whether the basis behind it is settled, and a comment cannot be read at runtime - so the
    /// state lives here and the suite asserts it.</para>
    /// <para><b>History, kept because it explains the shape.</b> The values shipped unconfirmed while <see cref="Result.IsComplete"/>
    /// was unreachable - every planet withholds Kala and Chesta, so a partial total understates strength and an
    /// unconfirmed threshold could not mislead anyone. The owner has now confirmed the seven values verbatim
    /// (<c>api#116</c>), so <see cref="IsOwnerConfirmed"/> is true and the blocker message is unreachable in production.
    /// Confirming the THRESHOLD is not a decision about the tolerance in <c>#144</c>, which stays open and separate.</para>
    /// </remarks>
    /// <remarks>
    /// <para>
    /// <b>Lazy on purpose.</b> A static field initializer runs in declaration order, so reading
    /// <see cref="RequiredRupas"/> from it would see that field still null and throw a
    /// <see cref="TypeInitializationException"/> on the first touch of this type - which broke every Shadbala test at
    /// once instead of any of them clearly. A property defers the read until the table it depends on exists.
    /// </para>
    /// </remarks>
    /// <summary>Status string recorded for a confirmed basis.</summary>
    private const string ConfirmedStatus = DecisionStatus.Confirmed;

    /// <summary>The date the owner confirmed the required-rupas values (api#116).</summary>
    private const string ConfirmedOn = "2026-11-22";

    public static ThresholdBasisState ThresholdBasis => ThresholdBasisLazy.Value;

    private static readonly Lazy<ThresholdBasisState> ThresholdBasisLazy = new(() => new ThresholdBasisState(
        Status: ConfirmedStatus,
        IsOwnerConfirmed: true,
        OwnedBy: "api#116 (threshold basis) and #144 (tolerance decision)",
        Note: $"The classical required-rupas values were confirmed verbatim by the owner on {ConfirmedOn} "
              + "(Sun 5, Moon 6, Mars 5, Mercury 7, Jupiter 6.5, Venus 5.5, Saturn 5). The values are unchanged by that "
              + "confirmation; what changed is that they are now a settled decision rather than a provisional table. "
              + "This is a statement about the THRESHOLD only - it says nothing about the tolerance in #144, and "
              + "A Shadbala total is complete only when the chart supplies every component's input.",
        Thresholds: RequiredRupas
            .OrderBy(entry => entry.Key, StringComparer.Ordinal)
            .Select(entry => new ThresholdDecision(entry.Key, entry.Value, DecisionStatus.Confirmed, ConfirmedOn,
                "api#116"))
            .ToArray()));

    /// <summary>Classical required rupas, used as the comparison threshold. Versioned with the rule set.</summary>
    /// <remarks>
    /// These are the classical minimum rupas a planet needs to be considered strong. They are recorded here as engine
    /// config rather than in the API layer so that a future revision of the table is visible as a rules-version change
    /// instead of a silent redefinition of the same number.
    /// <para>
    /// <b>Not owner-confirmed.</b> See <see cref="ThresholdBasis"/>. Pinned by
    /// <c>ShadbalaThresholdBasisTests</c> so a correction to these numbers cannot arrive unnoticed inside an unrelated
    /// diff.
    /// </para>
    /// </remarks>
    private static readonly Dictionary<string, double> RequiredRupas = new(StringComparer.Ordinal)
    {
        ["Sun"] = 5.0,
        ["Moon"] = 6.0,
        ["Mars"] = 5.0,
        ["Mercury"] = 7.0,
        ["Jupiter"] = 6.5,
        ["Venus"] = 5.5,
        ["Saturn"] = 5.0
    };

    /// <summary>Natural (Naisargika) strength order, strongest first, as fractional rupas.</summary>
    /// <remarks>
    /// Fixed by the classical order Sun &gt; Moon &gt; Venus &gt; Jupiter &gt; Mercury &gt; Mars &gt; Saturn. Encoded as
    /// an explicit table rather than a formula over index, because the ordering is the rule and a formula would hide it.
    /// </remarks>
    private static readonly Dictionary<string, double> NaisargikaRupas = new(StringComparer.Ordinal)
    {
        ["Sun"] = 1.0,
        ["Moon"] = 0.8571428571428571,
        ["Venus"] = 0.7142857142857143,
        ["Jupiter"] = 0.5714285714285714,
        ["Mercury"] = 0.4285714285714285,
        ["Mars"] = 0.2857142857142857,
        ["Saturn"] = 0.1428571428571428
    };

    /// <summary>Virupas per rupa - the classical subunit conversion that every component must honour.</summary>
    public const double VirupasPerRupa = 60.0;

    /// <summary>
    /// Machine-readable state of a component. Present because a placeholder zero and a computed zero are identical in
    /// the numeric field, and only prose in <c>Basis</c> would distinguish them. A client summing components cannot read
    /// prose - and a total whose parts are only labelled in English is exactly the mistake this section refuses to make
    /// at the total level.
    /// </summary>
    public static class ComponentStates
    {
        /// <summary>Genuinely computed from chart data.</summary>
        public const string Computed = "computed";

        /// <summary>Not producible; carries no score. The value is present for shape only and must not be summed as
        /// strength.</summary>
        public const string Withheld = "withheld";

        /// <summary>Occupies the component slot but is not the classical quantity - e.g. Dig, which needs the
        /// unvalidated ascendant. No rule emits it since rules version -2 (Dig is computed or withheld); the state is
        /// kept because the UI contract's vocabulary includes it.</summary>
        public const string Placeholder = "placeholder";
    }

    /// <summary>One component's contribution, in rupas, with its own provenance and machine-readable state.</summary>
    public sealed record ComponentScore(string Component, double Rupas, string Basis, string State)
    {
        /// <summary>The named sub-parts the component was summed from, in virupas, in the classical order (e.g.
        /// Sthana: Uchcha, Saptavargaja, Ojayugma, Kendradi, Drekkana). Disclosure only: <see cref="Rupas"/> is the
        /// component's value. Drik lists one entry per aspecting planet (signed).</summary>
        public IReadOnlyList<SubPart> Parts { get; init; } = [];

        /// <summary>True only for a genuinely measured component. Placeholders and withheld entries are not strength.</summary>
        public bool CountsTowardTotal => string.Equals(State, ComponentStates.Computed, StringComparison.Ordinal);
    }

    /// <summary>One named sub-part of a component, in virupas.</summary>
    public sealed record SubPart(string Name, double Virupas);

    /// <summary>The strength of one planet, partial by construction until every component exists.</summary>
    public sealed record PlanetStrength(
        string Planet,
        IReadOnlyList<ComponentScore> Components,
        double TotalRupas,
        IReadOnlyList<string> ComponentsWithheld,
        double? RequiredRupas,
        double? RatioToThreshold,
        double? RupasToThreshold,
        IReadOnlyList<string> ComponentsInTotal,
        IReadOnlyList<string> ComponentsExcludedFromTotal)
    {
        /// <summary>
        /// False whenever any classical component is missing. A caller must check this before treating
        /// <see cref="RatioToThreshold"/> as comparable to the classical table.
        /// </summary>
        public bool IsComplete => ComponentsWithheld.Count == 0;

        /// <summary>
        /// Ishta Phala in virupas (0-60): the square root of Uchcha Bala times Chesta Bala (BPHS ch. 28 "Ishta and
        /// Kashta", Santhanam; B.V. Raman, "Graha and Bhava Balas"). Null when Chesta Bala is withheld for this chart.
        /// </summary>
        public double? IshtaPhala { get; init; }

        /// <summary>Kashta Phala in virupas (0-60): the square root of (60 - Uchcha) times (60 - Chesta). Null when
        /// Chesta Bala is withheld.</summary>
        public double? KashtaPhala { get; init; }

        /// <summary>
        /// Relative rank, 1 = strongest, by <see cref="RatioToThreshold"/> (total over required rupas - the comparison
        /// Raman tabulates as relative strength, so a planet with a high requirement is not flattered by a high total).
        /// Null unless every planet's total is complete: ranking partial totals would order unknown quantities.
        /// </summary>
        public int? Rank { get; init; }

        /// <summary>
        /// Components occupying a slot in the breakdown without being a measurement (e.g. Dig). Empty on a planet whose
        /// every produced component is genuinely computed.
        /// </summary>
        public IReadOnlyList<string> ComponentsPlaceholder =>
            Components.Where(component =>
                    string.Equals(component.State, ComponentStates.Placeholder, StringComparison.Ordinal))
                .Select(component => component.Component)
                .ToArray();
    }

    /// <summary>
    /// Whether the comparison threshold itself is settled (api#116).
    /// </summary>
    /// <param name="Status">Short machine-readable state, e.g. <c>owner-pending</c>.</param>
    /// <param name="IsOwnerConfirmed">True only when a named owner has confirmed or corrected the values. Flipping this
    /// is a real decision, paired with a <see cref="RulesVersion"/> change, never a maintenance edit.</param>
    /// <param name="OwnedBy">Which items own the decision, so a reader knows who to ask rather than assuming nobody.</param>
    /// <param name="Note">The sentence a consumer can display verbatim.</param>
    /// <param name="Thresholds">The decision recorded for each threshold value, one entry per planet. Present even
    /// when every value is confirmed, so the set of thresholds the engine ships and the set carrying a decision cannot
    /// diverge - an empty list would make an unrecorded value indistinguishable from a recorded one.</param>
    public sealed record ThresholdBasisState(
        string Status,
        bool IsOwnerConfirmed,
        string OwnedBy,
        string Note,
        IReadOnlyList<ThresholdDecision> Thresholds)
    {
        /// <summary>The decision recorded for one planet's threshold.</summary>
        public ThresholdDecision For(string planet) =>
            Thresholds.FirstOrDefault(entry => string.Equals(entry.Planet, planet, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"No threshold decision is recorded for '{planet}'.");

        /// <summary>
        /// The sentence shown if this basis were presented as unconfirmed, naming each value and its owner.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>This message is currently unreachable in production and that is deliberate.</b> The basis is confirmed, so
        /// no code path calls this to block a change. It is kept, and unit-tested directly, because the confirmation is
        /// reversible: if the owner later withdraws or corrects a value the blocker must be available again without
        /// someone reconstructing the wording from memory. Left untested it would rot, which is why a test exercises it
        /// against a synthetic unconfirmed state rather than leaving it to be discovered broken.
        /// </para>
        /// <para>
        /// It is built from <see cref="Thresholds"/> rather than written by hand, so it cannot drift from the values it
        /// describes. A hand-written message listing numbers goes stale on the first correction and is then worse than
        /// none, because it points the reader at the wrong number with full confidence.
        /// </para>
        /// </remarks>
        public string BlockingMessage(string rulesVersion) =>
            $"Shadbala can now return a complete result while {rulesVersion} carries no owner confirmation. "
            + $"Unconfirmed thresholds ({Status}), owned by {OwnedBy}: "
            + string.Join("; ", Thresholds.Select(entry =>
                $"{entry.Planet} = {entry.Rupas.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}"
                + $" rupas [{entry.OwnedBy}]"))
            + ". A complete ratio is no longer visibly provisional, so these values must be confirmed or corrected by "
            + "the owner and the rules version must move with them. Do not resolve this by widening the assertion, "
            + "deleting the completeness check, or flipping IsOwnerConfirmed without a recorded decision - each of "
            + "those is the silent switch this gate exists to prevent.";
    }

    /// <summary>Decision state of one threshold value.</summary>
    public static class DecisionStatus
    {
        /// <summary>Shipped, published, and not yet confirmed by the owner.</summary>
        public const string OwnerPending = "owner-pending";

        /// <summary>Confirmed verbatim by the owner on a recorded date.</summary>
        public const string Confirmed = "owner-confirmed";
    }

    /// <summary>The recorded decision for one threshold value.</summary>
    /// <param name="Planet">The planet the value applies to.</param>
    /// <param name="Rupas">The required rupas the engine ships.</param>
    /// <param name="Status">One of <see cref="DecisionStatus"/>.</param>
    /// <param name="DecidedOn">The date the decision was recorded, ISO-8601, or null while pending.</param>
    /// <param name="OwnedBy">The item that owns the decision.</param>
    /// <remarks>
    /// Per-value rather than one table-level flag: a correction settles one planet and can leave the rest open, and a
    /// single bit would force the first confirmation to be a false statement about the other six.
    /// </remarks>
    public sealed record ThresholdDecision(
        string Planet,
        double Rupas,
        string Status,
        string? DecidedOn,
        string OwnedBy);


    /// <summary>One withheld input and why, at section level.</summary>
    public sealed record Gap(string Path, string Reason);

    /// <summary>The Shadbala section as a whole.</summary>
    /// <param name="Gaps">Every component or sub-part this chart could not produce, with its reason. Empty exactly when
    /// <see cref="IsComplete"/> is true.</param>
    public sealed record Result(
        string RulesVersion,
        string Unit,
        IReadOnlyList<PlanetStrength> Planets,
        IReadOnlyList<string> ComponentsWithheld,
        bool IsComplete,
        IReadOnlyList<Gap> Gaps);

    /// <summary>Positions-only computation: Sthana (without Kendradi), Naisargika and Drik; everything needing the
    /// ascendant or the birth moment is withheld.</summary>
    public static Result Compute(IReadOnlyDictionary<string, double> longitudeByPlanet) =>
        Compute(new ShadbalaChart(longitudeByPlanet, null, null));

    /// <summary>
    /// Computes every component this chart's inputs allow, for each planet.
    /// </summary>
    /// <exception cref="ArgumentException">A scored planet has no longitude. Scoring a planet at 0 degrees would
    /// produce a plausible wrong chart, so a missing planet is an error, not a zero.</exception>
    public static Result Compute(ShadbalaChart chart)
    {
        ArgumentNullException.ThrowIfNull(chart);
        var longitudes = chart.LongitudeByPlanet ?? throw new ArgumentNullException(nameof(chart));
        foreach (var planet in ScoredPlanets)
        {
            if (!longitudes.ContainsKey(planet))
            {
                throw new ArgumentException(
                    $"Missing sidereal longitude for '{planet}'; Shadbala cannot be computed partially per-planet.",
                    nameof(chart));
            }
        }

        var gaps = new List<Gap>();
        var ascendantReason = chart.AscendantWithheldReason ?? KundaliCalculationReasons.UnvalidatedReference;
        var madhyas = chart.AscendantLongitude is { } ascendant
            ? ShadbalaHouses.Madhyas(ascendant, chart.MidheavenLongitude)
            : null;
        if (madhyas is null)
        {
            gaps.Add(new Gap("Dig", ascendantReason));
            gaps.Add(new Gap(SubParts.Kendradi, ascendantReason));
        }

        var moment = chart.Moment;
        var day = moment?.Day;
        if (moment is null)
        {
            gaps.Add(new Gap("Kala", KundaliCalculationReasons.RequiresExactBirthTime));
            gaps.Add(new Gap("Chesta", KundaliCalculationReasons.RequiresExactBirthTime));
        }
        else if (day is null)
        {
            gaps.Add(new Gap("Kala", KundaliCalculationReasons.NoSunriseOrSunset));
        }

        var warring = WarringPlanets(longitudes);
        if (warring.Count > 0 && day is not null)
            gaps.Add(new Gap(SubParts.Yuddha, KundaliCalculationReasons.RequiresPlanetaryLatitude));

        var planets = Ranked(ScoredPlanets
            .Select(planet => Score(planet, longitudes, chart.AscendantLongitude, madhyas, moment, day,
                warring.Contains(planet)))
            .ToArray());

        return new Result(RulesVersion, "rupas", planets,
            planets.SelectMany(planet => planet.ComponentsWithheld).Distinct(StringComparer.Ordinal).ToArray(),
            planets.All(planet => planet.IsComplete), gaps);
    }

    /// <summary>Assigns <see cref="PlanetStrength.Rank"/> by ratio when every total is complete; equal ratios share a
    /// rank (competition ranking).</summary>
    private static PlanetStrength[] Ranked(PlanetStrength[] planets)
    {
        if (!planets.All(planet => planet.IsComplete && planet.RatioToThreshold is not null))
            return planets;

        return planets
            .Select(planet => planet with
            {
                Rank = 1 + planets.Count(other => other.RatioToThreshold > planet.RatioToThreshold)
            })
            .ToArray();
    }

    /// <summary>Scores one planet from whatever inputs are present.</summary>
    private static PlanetStrength Score(string planet, IReadOnlyDictionary<string, double> longitudes,
        double? ascendant, double[]? madhyas, ShadbalaMoment? moment, ShadbalaDay? day, bool atWar)
    {
        var components = new List<ComponentScore>(AllComponents.Count);
        var withheld = new List<string>();

        var sthana = ShadbalaSthana.Parts(planet, longitudes, ascendant);
        components.Add(Computed("Sthana", sthana));
        if (ascendant is null)
            withheld.Add(SubParts.Kendradi);

        if (madhyas is not null)
        {
            components.Add(Computed("Dig",
                [new ShadbalaPart("Dig", ShadbalaDig.Virupas(planet, longitudes[planet], madhyas))]));
        }
        else
        {
            withheld.Add("Dig");
        }

        if (moment is not null && day is not null)
        {
            var kala = ShadbalaKala.Parts(planet, longitudes, moment, day);
            if (atWar)
                withheld.Add(SubParts.Yuddha);
            else if (StarPlanets.Contains(planet))
                kala = [.. kala, new ShadbalaPart(SubParts.Yuddha, 0.0)]; // no war: Yuddha Bala is nil (BPHS 27.20)
            components.Add(Computed("Kala", kala));
        }
        else
        {
            withheld.Add("Kala");
        }

        var chesta = Chesta(planet, longitudes, moment);
        if (chesta is not null)
            components.Add(Computed("Chesta", chesta));
        else
            withheld.Add("Chesta");

        components.Add(Computed("Naisargika", [new ShadbalaPart("Naisargika", NaisargikaRupas[planet] * VirupasPerRupa)]));
        components.Add(Computed("Drik", Drik(planet, longitudes)));

        // Only genuinely computed components contribute; the state is the same flag the total is built from, so the two
        // cannot drift apart.
        var total = components.Where(component => component.CountsTowardTotal).Sum(component => component.Rupas);
        var required = RequiredRupas[planet];

        var uchcha = sthana.First(part => part.Name == "Uchcha").Virupas;
        var chestaVirupas = chesta?.Sum(part => part.Virupas);
        return new PlanetStrength(
            planet,
            components,
            total,
            withheld,
            required,
            total / required,
            required - total,
            components.Where(component => component.CountsTowardTotal).Select(component => component.Component)
                .ToArray(),
            components.Where(component => !component.CountsTowardTotal).Select(component => component.Component)
                .ToArray())
        {
            IshtaPhala = chestaVirupas is { } c ? IshtaKashta.Ishta(uchcha, c) : null,
            KashtaPhala = chestaVirupas is { } k ? IshtaKashta.Kashta(uchcha, k) : null,
        };
    }

    /// <summary>
    /// Chesta Bala, or null when the birth moment is not available. The Sun's is his Ayana Bala and the Moon's her
    /// Paksha Bala (BPHS 27.18); the star planets use the Seeghra-kendra (27.24-25).
    /// </summary>
    private static IReadOnlyList<ShadbalaPart>? Chesta(string planet, IReadOnlyDictionary<string, double> longitudes,
        ShadbalaMoment? moment)
    {
        if (moment is null)
            return null;

        return planet switch
        {
            "Sun" => [new ShadbalaPart("Ayana", ShadbalaKala.Ayana("Sun", longitudes["Sun"] + moment.AyanamsaDegrees))],
            "Moon" => [new ShadbalaPart("Paksha", ShadbalaKala.Paksha("Moon", longitudes))],
            _ => [new ShadbalaPart("Kendra/3", ShadbalaChesta.ForStarPlanet(planet,
                longitudes[planet] + moment.AyanamsaDegrees, moment.JulianDayUt).Virupas)]
        };
    }

    /// <summary>
    /// Drik Bala (BPHS 27.19): a quarter of the drishti received from benefics added, a quarter of that from malefics
    /// subtracted. Every other scored planet's aspect is measured by degree (<see cref="ShadbalaDrishti.Value"/>).
    /// </summary>
    private static IReadOnlyList<ShadbalaPart> Drik(string planet, IReadOnlyDictionary<string, double> longitudes)
    {
        var parts = new List<ShadbalaPart>();
        foreach (var aspecting in ScoredPlanets)
        {
            if (aspecting == planet)
                continue;

            var drishti = ShadbalaDrishti.Value(aspecting, longitudes[aspecting], longitudes[planet]);
            if (drishti == 0.0)
                continue;

            var sign = ShadbalaDrishti.IsBenefic(aspecting, longitudes) ? 1.0 : -1.0;
            parts.Add(new ShadbalaPart(aspecting, sign * drishti / 4.0));
        }

        return parts;
    }

    /// <summary>Star planets within <see cref="WarOrbDegrees"/> of another star planet (BPHS 27.20).</summary>
    private static HashSet<string> WarringPlanets(IReadOnlyDictionary<string, double> longitudes)
    {
        var warring = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < StarPlanets.Length; i++)
        {
            for (var j = i + 1; j < StarPlanets.Length; j++)
            {
                if (PlanetaryDignity.AngularSeparation(longitudes[StarPlanets[i]], longitudes[StarPlanets[j]])
                    < WarOrbDegrees)
                {
                    warring.Add(StarPlanets[i]);
                    warring.Add(StarPlanets[j]);
                }
            }
        }

        return warring;
    }

    private static ComponentScore Computed(string component, IReadOnlyList<ShadbalaPart> parts) =>
        new(component, parts.Sum(part => part.Virupas) / VirupasPerRupa,
            parts.Count == 0 ? "no contributions (virupas 0)" : $"virupas: {ShadbalaFormat.Of(parts)}",
            ComponentStates.Computed)
        {
            Parts = parts.Select(part => new SubPart(part.Name, part.Virupas)).ToArray()
        };
}

/// <summary>
/// Ishta and Kashta Phala (BPHS ch. 28, Santhanam; B.V. Raman, "Graha and Bhava Balas"): the auspicious and
/// inauspicious potential of a planet, from its Uchcha and Chesta Bala in virupas.
/// </summary>
/// <remarks>
/// Ishta = sqrt(Uchcha x Chesta); Kashta = sqrt((60 - Uchcha) x (60 - Chesta)). Each input is clamped to 0-60 (the
/// range both Balas are defined over) so a rounding excursion cannot take a square root of a negative number. For the
/// luminaries the Chesta used is the one this engine reports under BPHS 27.18 (the Sun's Ayana Bala, the Moon's Paksha
/// Bala), which is Raman's convention.
/// </remarks>
public static class IshtaKashta
{
    public static double Ishta(double uchchaVirupas, double chestaVirupas) =>
        Math.Sqrt(Clamp(uchchaVirupas) * Clamp(chestaVirupas));

    public static double Kashta(double uchchaVirupas, double chestaVirupas) =>
        Math.Sqrt((60.0 - Clamp(uchchaVirupas)) * (60.0 - Clamp(chestaVirupas)));

    private static double Clamp(double virupas) => Math.Clamp(virupas, 0.0, 60.0);
}
