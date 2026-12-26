using System.Security.Claims;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.VedicProfiles.Shared;
using MyVedicStar.Shared.Exceptions;

namespace MyVedicStar.Kundali.Business;

internal sealed partial class KundaliFacade(IKundaliProfileReader profiles, IKundaliRepository repository,
    IKundaliAlertRepository alerts,
    KundaliValidator validator, KundaliEngineVersions versions, IKundaliAstronomyMetadataReader metadataReader,
    IKundaliCalculationEngine calculationEngine, IKundaliDivisionalMapper divisionalMapper,
    IKundaliBhavaRules bhavaRules,
    IKundaliDignityRules dignityRules, IKundaliAshtakavargaRules ashtakavargaRules,
    IKundaliAshtakootaRules ashtakootaRules,
    IKundaliShadbalaRules shadbalaRules,
    IKundaliYogaRules yogaRules,
    KundaliYogaSourcing yogaSourcing,
    IKundaliInterpretationNarrator interpreter,
    TimeProvider clock,
    IKundaliResultCache cache,
    IKundaliReportStore reportStore,
    IKundaliReportRenderer reportRenderer,
    IKundaliVarshaphalStore varshaphalStore,
    IKundaliReportDocumentStore reportDocuments,
    IKundaliProfileDeletion deletion,
    IKundaliDetailsFacade details,
    IKundaliSystemsFacade systems) : IKundaliFacade
{

    public async Task<KundaliView> GetAsync(ClaimsPrincipal user, Guid profileId, CancellationToken token)
    {
        var accountId = await profiles.GetRegisteredAccountIdAsync(user, token);
        // Ownership is proved by reading the profile as this principal, not by trusting the path id: a foreign
        // profile must be indistinguishable from a missing one. The profile's own revision is what the result is
        // judged against, so it is read on every path rather than cached.
        var snapshot = await ReadOwnedSnapshotAsync(user, profileId, token);
        // Effective settings are resolved on every read rather than stored on the aggregate (KUN-18), so a client
        // always sees what would apply if a generation ran now. Attached together with the revision verdict (KUN-21)
        // so neither fact can go stale silently.
        var metadata = await metadataReader.GetAsync(user, token);
        var settings = new KundaliEffectiveSettings(metadata.Ayanamsa,
            (await repository.GetPreferencesAsync(accountId, profileId, token))?.ChartStyle ?? DefaultPreferences().ChartStyle);
        var view = await repository.GetAsync(accountId, profileId, snapshot.ProfileRevision, token)
            ?? EmptyView(profileId);
        return Stamped(view, accountId, snapshot.ProfileRevision, ashtakavargaRules.RulesVersion, shadbalaRules.RulesVersion, yogaRules.RulesVersion) with { Settings = settings };
    }

    public async Task<KundaliView> GenerateAsync(ClaimsPrincipal user, Guid profileId, CancellationToken token)
    {
        var accountId = await profiles.GetRegisteredAccountIdAsync(user, token);
        var snapshot = await ReadOwnedSnapshotAsync(user, profileId, token);
        validator.ValidateSnapshot(snapshot);
        var provenance = await BuildProvenanceAsync(user, token);

        var existing = await repository.GetAsync(accountId, profileId, snapshot.ProfileRevision, token);
        if (existing is null)
            return Stamped(await UnlessDeletedAsync(user, accountId, await repository.EnsureAggregateWithRevisionAsync(
                accountId, profileId, snapshot, provenance, token), profileId), accountId, snapshot.ProfileRevision, ashtakavargaRules.RulesVersion, shadbalaRules.RulesVersion, yogaRules.RulesVersion);

        // Repeated clicks for identical inputs must not enqueue twice: return the running revision untouched.
        if (existing.CurrentRevision is { Status: KundaliGenerationStatus.Pending or KundaliGenerationStatus.Running }
            && existing.CurrentRevision.InputSnapshotHash == snapshot.ComputeHash()
            && existing.CurrentRevision.Provenance == provenance)
            return Stamped(existing, accountId, snapshot.ProfileRevision, ashtakavargaRules.RulesVersion, shadbalaRules.RulesVersion, yogaRules.RulesVersion);

        return Stamped(await UnlessDeletedAsync(user, accountId, await repository.AddRevisionAsync(accountId, profileId,
            existing.Aggregate.Revision, snapshot, provenance, token), profileId), accountId, snapshot.ProfileRevision, ashtakavargaRules.RulesVersion, shadbalaRules.RulesVersion, yogaRules.RulesVersion);
    }

    public async Task<KundaliView> RetryAsync(ClaimsPrincipal user, Guid profileId, CancellationToken token)
    {
        var accountId = await profiles.GetRegisteredAccountIdAsync(user, token);
        var snapshot = await ReadOwnedSnapshotAsync(user, profileId, token);
        validator.ValidateSnapshot(snapshot);
        var current = await repository.GetAsync(accountId, profileId, snapshot.ProfileRevision, token)
            ?? EmptyView(profileId);
        var provenance = await BuildProvenanceAsync(user, token);

        // Retry re-uses the snapshot; only a failure is retryable. Success or in-flight work is not silently redone.
        if (current.CurrentRevision is not { Status: KundaliGenerationStatus.Failed })
            throw new KundaliConflictException(KundaliErrors.NotRetryable);

        return Stamped(await UnlessDeletedAsync(user, accountId, await repository.AddRevisionAsync(accountId, profileId,
            current.Aggregate.Revision, snapshot, provenance, token), profileId), accountId, snapshot.ProfileRevision, ashtakavargaRules.RulesVersion, shadbalaRules.RulesVersion, yogaRules.RulesVersion);
    }

    public async Task<KundaliPreferences> GetPreferencesAsync(ClaimsPrincipal user, Guid profileId,
        CancellationToken token)
    {
        var accountId = await profiles.GetRegisteredAccountIdAsync(user, token);
        _ = await ReadOwnedSnapshotAsync(user, profileId, token);
        return await repository.GetPreferencesAsync(accountId, profileId, token) ?? DefaultPreferences();
    }

    public async Task<KundaliPreferences> SavePreferencesAsync(ClaimsPrincipal user, Guid profileId,
        string chartStyle, long revision, CancellationToken token)
    {
        var accountId = await profiles.GetRegisteredAccountIdAsync(user, token);
        _ = await ReadOwnedSnapshotAsync(user, profileId, token);
        validator.ValidateChartStyle(chartStyle);
        if (revision < 0) throw new ValidationException(KundaliErrors.InvalidConfig);
        return await UnlessDeletedAsync(user, accountId,
            await repository.SavePreferencesAsync(accountId, profileId, chartStyle, revision, token), profileId);
    }

    /// <summary>
    /// Called after every write for a profile. A deletion that ran since the profile was read has already removed what
    /// the profile had, so what was just written would stay for good: it is removed here and the profile reported as
    /// missing. A deletion that is still running removes it itself, after the profile row is gone.
    /// </summary>
    /// <remarks>The write is committed, so the caller disconnecting no longer stops the check.</remarks>
    private async Task<T> UnlessDeletedAsync<T>(ClaimsPrincipal user, Guid accountId, T written,
        params Guid[] profileIds)
    {
        foreach (var profileId in profileIds)
        {
            if (await profiles.GetSnapshotAsync(user, profileId, CancellationToken.None) is not null) continue;
            await deletion.DeleteAsync(accountId, profileId, CancellationToken.None);
            throw new ResourceNotFoundException(KundaliErrors.ProfileNotFound);
        }
        return written;
    }


    /// <summary>
    /// KUN-12: Shadbala per planet and Bhava Bala per house for an owned profile.
    /// </summary>
    /// <remarks>
    /// <para><b>All six Shadbala components and the three Bhava Bala components are computed</b> by the rules port
    /// (BPHS ch. 27). A component is withheld only when this chart lacks its input - Dig, Kendradi and Bhava Bala
    /// without the published ascendant, Kala and Chesta without an exact birth moment, Yuddha whenever two star planets
    /// are at war - and each withheld item is named in <c>Unsupported</c>; <c>Complete</c> is true only when nothing
    /// is.</para>
    /// </remarks>
    public async Task<KundaliBalaSection> GetBalaAsync(ClaimsPrincipal user, Guid profileId, CancellationToken token)
    {
        var display = await ReadOwnedDisplayAsync(user, profileId, token);
        var metadata = await metadataReader.GetAsync(user, token);

        var input = new KundaliEngineInput(
            display.BirthDate, display.BirthTimeMode, display.BirthTime, display.Latitude, display.Longitude,
            display.TimezoneId, metadata.Ayanamsa);
        var engine = calculationEngine.Calculate(input);

        var unsupported = new List<KundaliUnsupportedField>();

        var longitudeByPlanet = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var planet in shadbalaRules.ScoredPlanets)
        {
            var position = engine.GrahaPositions?.FirstOrDefault(p =>
                string.Equals(p.Graha, planet, StringComparison.Ordinal) && p.SiderealLongitude.HasValue);

            if (position?.SiderealLongitude is { } longitude)
                longitudeByPlanet[planet] = longitude;
        }

        // A planet with no position is a gap, not a zero. If any scored planet is missing, Shadbala is withheld whole:
        // computing seven planets' totals from six positions would rank a missing planet at the bottom for no reason
        // other than the engine not having looked at it.
        if (longitudeByPlanet.Count < shadbalaRules.ScoredPlanets.Count)
        {
            var missing = shadbalaRules.ScoredPlanets
                .Where(planet => !longitudeByPlanet.ContainsKey(planet))
                .ToArray();

            foreach (var planet in missing)
                unsupported.Add(new KundaliUnsupportedField(planet, KundaliUnsupportedReasons.EngineUnavailable));

            unsupported.Add(new KundaliUnsupportedField(nameof(KundaliBalaSection.Shadbala),
                KundaliUnsupportedReasons.EngineUnavailable));
        }

        if (longitudeByPlanet.Count < shadbalaRules.ScoredPlanets.Count)
        {
            // Bhava Bala needs the ascendant (its cusps) and the lords' Shadbala; the ascendant's own reason wins when
            // it is the one missing, because that is the cause a reader can act on.
            unsupported.Add(new KundaliUnsupportedField(nameof(KundaliBalaSection.BhavaBala),
                engine.SiderealAscendantLongitude is null
                    ? AscendantReasonOf(engine)
                    : KundaliUnsupportedReasons.EngineUnavailable));
            return new KundaliBalaSection(shadbalaRules.RulesVersion, shadbalaRules.Unit, false, [], [], unsupported);
        }

        var computed = shadbalaRules.Compute(new KundaliBalaInput(input, longitudeByPlanet,
            engine.SiderealAscendantLongitude,
            engine.SiderealAscendantLongitude is null ? AscendantReasonOf(engine) : null));

        return KundaliBalaSectionMapper.ToSection(shadbalaRules.RulesVersion, shadbalaRules.Unit, computed,
            unsupported);
    }


    /// <summary>
    /// KUN-10: yoga and dosha assessments for an owned profile.
    /// </summary>
    /// <remarks>
    /// <para><b>Present and withheld coexist.</b> <c>Evaluated</c> carries finished claims - satisfied or failed.
    /// <c>NotEvaluated</c> carries combinations that were never tested, each enumerated by name with its own reason. Both
    /// live in one payload and every entry carries its own completeness, because a section-level caveat would let a caller
    /// read the satisfied list and never learn that half the catalogue was never looked at.</para>
    /// <para><b>Why some rules are not evaluated.</b> Only sign placements are published for all nine grahas today; the
    /// ascendant is published only when it passes its reference gate. Rules that need a house frame - Manglik, in its
    /// owner-approved Lagna-only form - receive it when published and are otherwise reported indeterminate rather than
    /// redefined from the Moon, which would be a different quantity under the same name.</para>
    /// </remarks>
    public async Task<KundaliYogasSection> GetYogasAsync(ClaimsPrincipal user, Guid profileId, CancellationToken token)
    {
        var display = await ReadOwnedDisplayAsync(user, profileId, token);
        var metadata = await metadataReader.GetAsync(user, token);

        var engine = calculationEngine.Calculate(new KundaliEngineInput(
            display.BirthDate, display.BirthTimeMode, display.BirthTime, display.Latitude, display.Longitude,
            display.TimezoneId, metadata.Ayanamsa));

        var unsupported = new List<KundaliUnsupportedField>();

        // Only grahas with a published longitude reach the catalogue. A graha that is withheld simply does not appear, so
        // each rule reports it by name as an untested component rather than the whole section being disabled.
        var evaluation = yogaRules.Evaluate(BuildSignByGraha(engine), BuildLongitudeByGraha(engine));

        // A withheld graha is surfaced once at the section level too, so a consumer that renders only NotEvaluated still
        // sees why. The per-assessment reasons remain the authoritative explanation.
        foreach (var position in (engine.GrahaPositions ?? []).Where(p => !p.SiderealLongitude.HasValue))
            unsupported.Add(new KundaliUnsupportedField(position.Graha, KundaliUnsupportedReasons.UnvalidatedReference));

        if (evaluation.NotEvaluated.Count > 0)
            unsupported.Add(new KundaliUnsupportedField(nameof(KundaliYogasSection.NotEvaluated),
                KundaliUnsupportedReasons.UnvalidatedReference));

        // The Rule Engine's verdict replaces Star's for every yoga it decides; Star's own verdicts stay for the rest, and
        // are the whole answer when the engine is off or unavailable.
        var (evaluated, notEvaluated) = await yogaSourcing.ResolveAsync(
            // The start-up warm-up reads this section as nobody.
            user.Identity is null ? Guid.Empty : await profiles.GetRegisteredAccountIdAsync(user, token),
            evaluation.Evaluated.Select(MapYoga).ToArray(), evaluation.NotEvaluated.Select(MapYoga).ToArray(),
            engine, metadata, display.BirthTimeMode, token);

        return new KundaliYogasSection(evaluation.RulesVersion, evaluated, notEvaluated, unsupported);
    }

    private static KundaliYogaAssessment MapYoga(KundaliYogaResult result) => new(
        result.Code,
        result.Name,
        result.Scope,
        result.Status,
        result.Conditions.Select(condition => new KundaliYogaCondition(condition.Text, condition.Truth)).ToArray(),
        result.Supporting,
        result.Opposing,
        result.Exceptions,
        result.Cancellations,
        result.Complete,
        result.Reason,
        result.UntestedComponents);

    /// <summary>Sign index 0..11 from a sign name, matching the engine's vocabulary.</summary>
    private static int SignIndex(string sign)
    {
        for (var index = 0; index < KundaliSigns.All.Count; index++)
        {
            if (string.Equals(KundaliSigns.All[index], sign, StringComparison.Ordinal))
                return index;
        }

        // An unrecognised sign name is a contract defect, not data: the engine and the shared vocabulary must agree.
        throw new ArgumentOutOfRangeException(nameof(sign), sign, "Unrecognised sign name from the calculation engine.");
    }

    /// <summary>
    /// KUN-14 interpretations for one domain (api#54). Every domain in the closed set is returned with its own status
    /// and reason: the requested one is narrated, the rest carry their own reason for not being narrated in this
    /// response. A refusal to narrate never removes the domain from the payload.
    /// </summary>
    /// <remarks>
    /// <para><b>Only published positions become factors.</b> A graha the engine withheld contributes nothing, so a domain
    /// with no factors is reported <c>not-evaluated</c> with <c>input-missing</c> - "we did not have the inputs" - rather
    /// than being narrated from a partial chart or withheld as if the product had declined.</para>
    /// <para><b>Not-requested is not withheld.</b> A domain that was not asked for in this call is reported with the
    /// <c>not-requested</c> reason under <c>not-evaluated</c>, because saying "withheld" about a domain nobody asked for
    /// would invent an assessment that never happened.</para>
    /// </remarks>
    public async Task<KundaliInterpretationsSection> GetInterpretationsAsync(ClaimsPrincipal user, Guid profileId,
        string? domain, CancellationToken token)
    {
        // An ABSENT domain means "no filter": every domain in the closed set is returned, un-narrated, with its own
        // reason. A domain that IS supplied but is not in the closed set is a 400 - the two cases are deliberately not
        // collapsed, because treating absent as unknown would break the plain route.
        var domainSupplied = !string.IsNullOrWhiteSpace(domain);
        if (domainSupplied && !KundaliInterpretationDomains.IsKnown(domain))
            throw new ValidationException(KundaliErrors.InvalidInterpretationDomain);

        var display = await ReadOwnedDisplayAsync(user, profileId, token);
        var snapshot = await ReadOwnedSnapshotAsync(user, profileId, token);
        var metadata = await metadataReader.GetAsync(user, token);

        var engine = calculationEngine.Calculate(new KundaliEngineInput(
            display.BirthDate, display.BirthTimeMode, display.BirthTime, display.Latitude, display.Longitude,
            display.TimezoneId, metadata.Ayanamsa));

        var published = (engine.GrahaPositions ?? [])
            .Where(position => position.SiderealLongitude.HasValue && position.Sign is not null)
            .Select(position => (position.Graha, position.Sign))
            .ToArray();

        var verdicts = new Dictionary<string, InterpretationVerdict>(StringComparer.Ordinal);
        if (domainSupplied)
        {
            var factors = InterpretationFactors.For(domain!, published);
            verdicts[domain!] = factors.Count == 0
                ? InterpretationRule.NotEvaluated(domain!, KundaliInterpretationReasons.InputMissing)
                : await interpreter.NarrateAsync(domain!, "en", snapshot.ProfileRevision, factors, token);
        }

        // Domains not narrated in this response say so individually; "not requested" is not "withheld", which would
        // claim an assessment that never happened.
        var missing = KundaliInterpretationDomains.All
            .Where(other => !verdicts.ContainsKey(other))
            .ToDictionary(other => other, _ => KundaliInterpretationReasons.NotRequested, StringComparer.Ordinal);

        return InterpretationSection.Compose(
            snapshot.ProfileRevision,
            "en",
            interpreter.PromptVersion,
            interpreter.Fingerprint,
            verdicts,
            missing);
    }

    /// <summary>Furthest Varsha year served, counted from birth. Beyond any lifespan, and inside every ephemeris span.</summary>
    private const int MaximumVarshaYears = 150;

    /// <summary>
    /// KUN-14 (api#210, api#320): the Varshaphal for one owned profile and year.
    /// </summary>
    /// <remarks>
    /// <para>The READ is ownership-scoped: a foreign or missing id raises the same not-found every other section raises,
    /// so this route cannot be used to probe for another account's profile ids.</para>
    /// <para>Persistence is per (profile, revision, year), the owner ruling on the store: the first request for a year
    /// finds the return and stores it, and every later one casts the chart at the stored instant rather than searching
    /// again. A new profile revision is a new key, so an edited birth time never reads a return found for the old one.</para>
    /// </remarks>
    public async Task<KundaliVarshaphalSection> GetVarshaphalAsync(ClaimsPrincipal user, Guid profileId, int? year,
        CancellationToken token)
    {
        var accountId = await profiles.GetRegisteredAccountIdAsync(user, token);
        var snapshot = await ReadOwnedSnapshotAsync(user, profileId, token);
        var metadata = await metadataReader.GetAsync(user, token);
        var input = new KundaliEngineInput(snapshot.DateOfBirth, snapshot.BirthTimeMode, snapshot.BirthTime,
            snapshot.Latitude, snapshot.Longitude, snapshot.TimezoneId, metadata.Ayanamsa);

        var resolvedYear = year ?? CurrentVarshaYear(input);
        ValidateVarshaYear(resolvedYear, snapshot.DateOfBirth.Year);

        var stored = await varshaphalStore.FindAsync(accountId, profileId, snapshot.ProfileRevision, resolvedYear,
            token);
        var chart = calculationEngine.CalculateAnnualChart(new KundaliAnnualChartQuery(input, resolvedYear,
            stored is { IsPublishable: true } ? stored.ReturnInstantUtc : null));

        if (chart.ReturnInstantUtc is not { } returnInstant || chart.NatalSunSiderealLongitude is not { } natalSun)
            return KundaliVarshaphalSection.Unavailable(VarshaphalGapReason(snapshot));

        if (stored is null)
            await UnlessDeletedAsync(user, accountId, await varshaphalStore.SaveAsync(accountId, profileId,
                new KundaliVarshaphal(profileId, snapshot.ProfileRevision, resolvedYear, KundaliVarshaphalStatuses.Ready,
                    null, returnInstant, natalSun, metadata.Ayanamsa, default, Guid.Empty), token), profileId);

        var grahas = (chart.GrahaPositions ?? [])
            .Where(graha => graha.SiderealLongitude.HasValue && graha.Sign is not null)
            .Select(graha => new KundaliAnnualGraha(graha.Graha, graha.SiderealLongitude!.Value, graha.Sign!))
            .ToArray();
        var withheld = chart.Gaps.Select(gap => new KundaliUnsupportedField(gap.Path, gap.Reason)).ToArray();

        return KundaliVarshaphalSection.Computed(new KundaliAnnualChart(resolvedYear, chart.CompletedYears,
            snapshot.ProfileRevision, returnInstant, natalSun, metadata.Ayanamsa, chart.AyanamsaDegrees ?? 0d, grahas,
            withheld, chart.AnnualAscendantSiderealLongitude,
            chart.MunthaSign is { } muntha ? KundaliSigns.NameOf(muntha) : null, chart.YearLord?.Graha));
    }

    /// <summary>
    /// The Varsha year running now: this year's return if it has already happened, otherwise last year's. Never the
    /// birth year itself, whose "return" is the birth.
    /// </summary>
    private int CurrentVarshaYear(KundaliEngineInput input)
    {
        var now = clock.GetUtcNow();
        var firstVarsha = input.BirthDate.Year + 1;
        if (now.Year <= firstVarsha) return firstVarsha;

        var thisYear = calculationEngine.CalculateAnnualChart(new KundaliAnnualChartQuery(input, now.Year, null));
        return thisYear.ReturnInstantUtc is { } instant && instant > now ? now.Year - 1 : now.Year;
    }

    private static void ValidateVarshaYear(int year, int birthYear)
    {
        if (year <= birthYear || year > birthYear + MaximumVarshaYears)
            throw new ValidationException(
                $"The Varshaphal year must be after the birth year and at most {MaximumVarshaYears} years after it.");
    }

    /// <summary>
    /// The section reason for an engine result with no return. Read from the profile, not inferred from engine gaps: a
    /// profile with an exact time and no return is a search failure, never a birth-time fault.
    /// </summary>
    private static string VarshaphalGapReason(KundaliInputSnapshot snapshot) => snapshot switch
    {
        { HasExactBirthTime: true } => KundaliVarshaphalReasons.SolarReturnNotFound,
        { BirthTimeMode: MyVedicStar.VedicProfiles.Shared.BirthTimeMode.Approximate } =>
            KundaliVarshaphalReasons.BirthTimeApproximate,
        _ => KundaliVarshaphalReasons.BirthTimeUnknown
    };

    public KundaliCapabilityReport GetCapabilities() => KundaliCapabilities.Report();

    /// <summary>
    /// KUN-22 propagation. The profile revision is not compared here by the caller: the profile is read as the
    /// principal, the change kind is classified, and the persistence layer applies the compare-and-swap so a concurrent
    /// edit cannot be silently folded into this one.
    /// </summary>
    public async Task<KundaliProfileChangeResult> ApplyProfileChangeAsync(ClaimsPrincipal user, Guid profileId,
        long profileRevision, string changeKind, CancellationToken token)
    {
        if (!KundaliProfileChangeKinds.All.Contains(changeKind, StringComparer.Ordinal))
            throw new ValidationException(KundaliErrors.InvalidGenerationRequest);
        if (profileRevision <= 0)
            throw new ValidationException(KundaliErrors.InvalidGenerationRequest);

        var accountId = await profiles.GetRegisteredAccountIdAsync(user, token);
        var snapshot = await ReadOwnedSnapshotAsync(user, profileId, token);

        // The profile's present revision is read, not assumed: a caller-supplied revision could otherwise cancel work
        // for a revision the profile has not reached.
        var result = await repository.ApplyProfileChangeAsync(accountId, profileId,
            Math.Max(0, snapshot.ProfileRevision - 1), snapshot.ProfileRevision, changeKind, token);

        // A display change does not touch calculated data by construction, so it costs no engine call and no cache work:
        // a result computed from the same birth inputs is still correct after a rename. Every other kind changes what
        // the cache key is built from, so the previous entry can never be read again and is removed eagerly rather than
        // waiting for its lifetime to run out.
        if (!result.DisplayOnly)
        {
            var provenance = await BuildProvenanceAsync(user, token);
            await cache.RemoveAsync(KundaliCacheKeys.Section(
                KundaliCacheKeys.RevisionKey(accountId, profileId, snapshot.ProfileRevision, provenance,
                    RuleSetVersions(provenance, ashtakavargaRules.RulesVersion, shadbalaRules.RulesVersion, yogaRules.RulesVersion)), profileId,
                KundaliSections.Overview), token);
        }

        return result;
    }

    /// <summary>
    /// KUN-22 admission of a background result. The stored revision is compared with the profile as it is now and with
    /// the present version tuple; a mismatch is discarded with a reason rather than published.
    /// </summary>
    public async Task<KundaliBackgroundResultDisposition> DiscardObsoleteResultAsync(ClaimsPrincipal user,
        Guid profileId, Guid revisionId, CancellationToken token)
    {
        var accountId = await profiles.GetRegisteredAccountIdAsync(user, token);
        var snapshot = await ReadOwnedSnapshotAsync(user, profileId, token);
        var current = await repository.GetAsync(accountId, profileId, snapshot.ProfileRevision, token);
        var stored = await repository.GetSectionsAsync(accountId, profileId, revisionId, token);

        if (stored is null)
            return new KundaliBackgroundResultDisposition(false,
                KundaliBackgroundResultDisposition.Reasons.NotFound, revisionId, 0, 0, snapshot.ProfileRevision);

        if (current?.CurrentRevision is { } active && active.RevisionId != revisionId)
            return new KundaliBackgroundResultDisposition(false,
                KundaliBackgroundResultDisposition.Reasons.Superseded, revisionId, stored.Revision,
                stored.ProfileRevision, snapshot.ProfileRevision);

        if (stored.ProfileRevision != snapshot.ProfileRevision)
            return new KundaliBackgroundResultDisposition(false,
                KundaliBackgroundResultDisposition.Reasons.ProfileRevisionChanged, revisionId, stored.Revision,
                stored.ProfileRevision, snapshot.ProfileRevision);

        var provenance = await BuildProvenanceAsync(user, token);
        if (current?.CurrentRevision is { } revision && revision.RevisionId == revisionId
            && revision.Provenance != provenance)
            return new KundaliBackgroundResultDisposition(false,
                KundaliBackgroundResultDisposition.Reasons.ProvenanceChanged, revisionId, stored.Revision,
                stored.ProfileRevision, snapshot.ProfileRevision);

        return new KundaliBackgroundResultDisposition(true, null, revisionId, stored.Revision,
            stored.ProfileRevision, snapshot.ProfileRevision);
    }

    /// <summary>
    /// KUN-21 section read. The result is served from the account-scoped cache when the cached copy belongs to the
    /// profile's present revision and the versions that produced it, and is recomputed otherwise. A cache failure is a
    /// miss, never an error, and a cached payload is never trusted for freshness: the freshness envelope is compared
    /// before the copy is returned and the copy is discarded when it disagrees.
    /// </summary>
    public async Task<KundaliOverview> GetOverviewAsync(ClaimsPrincipal user, Guid profileId, CancellationToken token)
    {
        var accountId = await profiles.GetRegisteredAccountIdAsync(user, token);
        var snapshot = await ReadOwnedSnapshotAsync(user, profileId, token);
        var display = await ReadOwnedDisplayAsync(user, profileId, token);
        var provenance = await BuildProvenanceAsync(user, token);

        var revisionKey = KundaliCacheKeys.RevisionKey(accountId, profileId, snapshot.ProfileRevision, provenance,
            RuleSetVersions(provenance, ashtakavargaRules.RulesVersion, shadbalaRules.RulesVersion, yogaRules.RulesVersion));
        var key = KundaliCacheKeys.Section(revisionKey, profileId, KundaliSections.Overview);
        var now = clock.GetUtcNow();

        // The key already contains the revision and versions, so a copy under this key cannot be another revision's
        // result; the envelope check additionally rejects a copy whose dasha highlight has crossed its boundary.
        var cached = await ReadCacheAsync<KundaliOverview>(key, token);
        if (KundaliFreshness.IsServable(cached, now)) return cached! with { BirthDetails = ToBirthDetails(display) };

        return await ProjectAndCacheOverviewAsync(user, profileId, snapshot, display, provenance, revisionKey, key,
            token);
    }

    /// <summary>Computes a section payload and caches it under its revision key, discarding it when the profile moved
    /// while it was being computed.</summary>
    private async Task<KundaliOverview> ProjectAndCacheOverviewAsync(ClaimsPrincipal user, Guid profileId,
        KundaliInputSnapshot snapshot, KundaliProfileDisplay display, KundaliProvenance provenance,
        string revisionKey, string key, CancellationToken token)
    {
        var computed = await ComputeOverviewAsync(user, profileId, display, provenance, token);

        // Compare-and-swap against the profile as it is now: a payload computed for a revision the profile has since
        // left is obsolete work (KUN-22) and is discarded, not cached and not returned as current.
        var latest = await ReadOwnedSnapshotAsync(user, profileId, token);
        if (latest.ProfileRevision != snapshot.ProfileRevision)
        {
            await cache.RemoveAsync(key, token);
            throw new KundaliConflictException(KundaliErrors.ProfileChanged);
        }

        var now = clock.GetUtcNow();
        var boundary = KundaliFreshness.CurrentDashaBoundary(computed.MahadashaChain, now);
        // The chain is a derivation aid, not part of the published payload (and a cached copy must not carry it twice).
        var overview = computed with { MahadashaChain = null };
        var stamped = overview with
        {
            Freshness = new KundaliResultFreshness(profileId, snapshot.ProfileRevision, revisionKey,
                snapshot.ComputeHash(), provenance, now, boundary)
        };

        // Validity is bounded by the dasha boundary, not by an arbitrary lifetime: the current dasha highlight is the
        // only part of this payload that changes without a revision change.
        // The birth details are left out and added again from the profile on every read: the cache has no way to find the
        // copies of a deleted profile.
        await WriteCacheAsync(key, stamped with { BirthDetails = NotCached }, boundary ?? now + CacheCeiling, token);
        return stamped;
    }

    private static readonly KundaliBirthDetails NotCached = new(null, default, KundaliBirthTimeMode.Unknown, null, null,
        null, "", 0, 0, "");

    /// <summary>Backstop lifetime for a payload that carries no boundary of its own. The revision key, not this
    /// lifetime, is what prevents a stale revision being served.</summary>
    private static readonly TimeSpan CacheCeiling = TimeSpan.FromHours(12);

    private const string CachePolicy = "kundali";

    private async Task<T?> ReadCacheAsync<T>(string key, CancellationToken token) where T : class
    {
        try { return await cache.GetAsync<T>(key, token); }
        catch (Exception) { return null; }
    }

    private async Task WriteCacheAsync<T>(string key, T value, DateTimeOffset validUntil, CancellationToken token)
        where T : class
    {
        try { await cache.SetAsync(key, value, validUntil, CachePolicy, token); }
        catch (Exception) { /* the persisted result is the source of truth; a cache failure is not a request failure */ }
    }

    private async Task<KundaliOverview> ComputeOverviewAsync(ClaimsPrincipal user, Guid profileId,
        KundaliProfileDisplay display, KundaliProvenance provenance, CancellationToken token)
    {
        var metadata = await metadataReader.GetAsync(user, token);

        var unsupported = new List<KundaliUnsupportedField>();

        // The engine computes sun and moon signs when the birth time is exact; anything it withholds is reported
        // with the engine's own capability-specific reason rather than a blanket engine-unavailable.
        var engine = calculationEngine.Calculate(new KundaliEngineInput(
            display.BirthDate, display.BirthTimeMode, display.BirthTime, display.Latitude, display.Longitude,
            display.TimezoneId, metadata.Ayanamsa));

        // The ascendant is published only when the engine published it (exact birth time and a passed reference
        // gate). When it did not, the engine's own gap names why; an engine that gave neither a value nor a reason is
        // still reported, as unvalidated, rather than leaving a silent absence.
        if (engine.SiderealAscendantLongitude is null
            && !engine.Gaps.Any(gap => gap.Path == nameof(KundaliOverview.Ascendant)))
            AddUnsupported(unsupported, nameof(KundaliOverview.Ascendant),
                KundaliUnsupportedReasons.UnvalidatedReference);

        // Presenting placements needs divisional charts and shadbala, neither of which exists yet.
        AddUnsupported(unsupported, nameof(KundaliOverview.KeyPlacements),
            KundaliUnsupportedReasons.EngineUnavailable);

        // Anything the engine itself withheld (for example because the birth time is not exact) is surfaced with
        // its own reason, so a caller can distinguish an indeterminate value from an unimplemented one.
        foreach (var gap in engine.Gaps)
            AddUnsupported(unsupported, gap.Path, gap.Reason);

        return new KundaliOverview(
            profileId,
            ToBirthDetails(display),
            new KundaliOverviewConventions(metadata.EphemerisProvider, metadata.EphemerisVersion, metadata.Ayanamsa,
                metadata.HouseSystem, metadata.NodeType, metadata.Zodiac),
            Ascendant: engine.SiderealAscendantLongitude is { } ascendant ? AscendantOf(ascendant) : null,
            MoonSign: engine.MoonSign is { } moon ? KundaliSigns.NameOf(moon) : null,
            SunSign: engine.SunSign is { } sun ? KundaliSigns.NameOf(sun) : null,
            CurrentDasha: CurrentDashaOf(engine, unsupported),
            KeyPlacements: [],
            Unsupported: unsupported)
        {
            // Not part of the wire payload: the mahadasha chain the current highlight was selected from, so the
            // expiry boundary can be derived from the same periods rather than recomputed differently.
            MahadashaChain = engine.VimshottariMahadashas?
                .Select(period => new KundaliDasha(period.Lord, "Mahadasha", period.StartUtc, period.EndUtc))
                .ToArray()
        };
    }


    /// <summary>The dasha systems answered: Vimshottari (the default), Yogini and K. N. Rao's Chara. An unknown system is
    /// rejected rather than silently falling back to Vimshottari - the wrong system's dates would be far worse than an
    /// explicit refusal.</summary>
    private const string VimshottariSystem = "vimshottari";
    private const string YoginiSystem = "yogini";
    private const string CharaSystem = "chara";

    /// <summary>The systems this module will answer for. Chara is published only when the engine published the ascendant
    /// and every graha it counts to; otherwise it is answered with the engine's reason rather than a rejection.</summary>
    private static readonly string[] KnownSystems = [VimshottariSystem, YoginiSystem, CharaSystem];

    public async Task<KundaliDashaTimeline> GetDashasAsync(ClaimsPrincipal user, Guid profileId, string? system,
        DateTimeOffset? at, CancellationToken token)
    {
        var requested = await ResolveDashaSystemAsync(user, system, token);

        // An unknown system is rejected, but a known-but-unavailable one is answered with a reason code: the two are
        // different claims and the caller must be able to tell "you asked for something that does not exist" from
        // "that system exists but is not yet proven".
        if (!KnownSystems.Contains(requested, StringComparer.Ordinal))
        {
            throw new ValidationException(
                "Unknown dasha system. Supported values are vimshottari, yogini and chara.");
        }

        var display = await ReadOwnedDisplayAsync(user, profileId, token);
        var metadata = await metadataReader.GetAsync(user, token);

        // Omitting "at" means server now. The resolved instant is echoed back, so a caller always knows which moment
        // the path describes rather than having to assume it matched its own clock.
        var queryAt = at ?? clock.GetUtcNow();

        var timeline = calculationEngine.CalculateDashaTimeline(new KundaliDashaQuery(
            new KundaliEngineInput(display.BirthDate, display.BirthTimeMode, display.BirthTime, display.Latitude,
                display.Longitude, display.TimezoneId, metadata.Ayanamsa),
            queryAt));

        var gaps = timeline.Gaps
            .Select(gap => new KundaliUnsupportedField(gap.Path, gap.Reason))
            .ToList();

        var (mahadashas, path) = requested switch
        {
            YoginiSystem => BuildYogini(timeline, gaps),
            CharaSystem => BuildChara(timeline, gaps),
            _ => (timeline.Mahadashas.Select(ToDasha).ToArray(),
                timeline.PeriodPath.Select(level => new KundaliDasha(level.Lord, level.Level, level.StartUtc,
                    level.EndUtc)).ToArray())
        };

        return new KundaliDashaTimeline(
            requested,
            display.TimezoneId,
            timeline.MoonSiderealLongitude,
            queryAt,
            mahadashas,
            path,
            gaps.ToArray());
    }

    /// <summary>The system a dasha read describes: the one named by the request, otherwise the account's saved
    /// dasha system. A saved value this module does not know falls back to Vimshottari rather than failing the read.</summary>
    private async Task<string> ResolveDashaSystemAsync(ClaimsPrincipal user, string? system, CancellationToken token)
    {
        if (!string.IsNullOrWhiteSpace(system)) return system.Trim().ToLowerInvariant();
        var saved = (await profiles.GetDashaSystemAsync(user, token))?.Trim().ToLowerInvariant();
        return saved is not null && KnownSystems.Contains(saved, StringComparer.Ordinal) ? saved : VimshottariSystem;
    }

    /// <summary>Levels each system can be drilled to: Vimshottari four, Yogini and Chara two.</summary>
    private static int DashaLevelsOf(string system) => system == VimshottariSystem ? 4 : 2;

    public async Task<KundaliDashaPeriods> GetDashaPeriodsAsync(ClaimsPrincipal user, Guid profileId, string? system,
        IReadOnlyList<int> path, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(path);
        var requested = await ResolveDashaSystemAsync(user, system, token);
        if (!KnownSystems.Contains(requested, StringComparer.Ordinal))
        {
            throw new ValidationException(
                "Unknown dasha system. Supported values are vimshottari, yogini and chara.");
        }

        if (path.Count >= DashaLevelsOf(requested) || path.Any(index => index < 0))
        {
            throw new ValidationException(KundaliErrors.InvalidDashaPath);
        }

        var display = await ReadOwnedDisplayAsync(user, profileId, token);
        var metadata = await metadataReader.GetAsync(user, token);
        var timeline = calculationEngine.CalculateDashaTimeline(new KundaliDashaQuery(
            new KundaliEngineInput(display.BirthDate, display.BirthTimeMode, display.BirthTime, display.Latitude,
                display.Longitude, display.TimezoneId, metadata.Ayanamsa),
            clock.GetUtcNow(), requested, path));

        var gaps = timeline.Gaps.Select(gap => new KundaliUnsupportedField(gap.Path, gap.Reason)).ToList();
        if (timeline.Children is not { } children)
        {
            // The system's timeline is withheld for this chart; the engine's gaps say why.
            gaps.Add(new KundaliUnsupportedField(DashaPath.Periods, KundaliUnsupportedReasons.EngineUnavailable));
            return new KundaliDashaPeriods(requested, display.TimezoneId, path, [], [], gaps.ToArray());
        }

        if (!children.Found)
            throw new ValidationException(KundaliErrors.InvalidDashaPath);

        return new KundaliDashaPeriods(requested, display.TimezoneId, path,
            children.Chain.Select(ToDasha).ToArray(), children.Children.Select(ToDasha).ToArray(), gaps.ToArray());
    }

    private static KundaliDasha ToDasha(KundaliEngineDashaLevel level) =>
        new(level.Lord, level.Level, level.StartUtc, level.EndUtc);

    /// <summary>Gap paths used by the dasha section. Constants rather than literals so the reason and the field it
    /// describes cannot drift apart.</summary>
    private static class DashaPath
    {
        internal const string Mahadashas = "Mahadashas";
        internal const string PeriodPath = "PeriodPath";
        internal const string Yogini = "YoginiPeriods";
        internal const string Chara = "CharaSignPeriods";
        internal const string Periods = "Periods";
    }


    /// <summary>Yogini periods rendered as dasha entries; the path is the dasha and antardasha containing the
    /// instant.</summary>
    private static (IReadOnlyList<KundaliDasha> Periods, IReadOnlyList<KundaliDasha> Path) BuildYogini(
        KundaliEngineDashaTimeline timeline, List<KundaliUnsupportedField> gaps)
    {
        if (timeline.YoginiPeriods is not { Count: > 0 } yogini)
        {
            // A null list means the engine withheld Yogini entirely and has already given its own reason; a present
            // but empty list would mean it returned nothing without explaining, which is also a gap we must state.
            if (timeline.YoginiPeriods is null &&
                !gaps.Any(gap => gap.Path == DashaPath.Yogini))
            {
                gaps.Add(new KundaliUnsupportedField(DashaPath.Yogini,
                    KundaliUnsupportedReasons.EngineUnavailable));
            }

            return ([], []);
        }

        var periods = yogini
            .Select(period => new KundaliDasha(period.Name, "Yogini", period.StartUtc, period.EndUtc))
            .ToArray();

        // The Yogini dasha and antardasha containing the instant; empty (never partial) outside the span.
        return (periods, (timeline.YoginiPeriodPath ?? [])
            .Select(level => new KundaliDasha(level.Lord, level.Level, level.StartUtc, level.EndUtc))
            .ToArray());
    }

    /// <summary>K. N. Rao's Chara mahadashas, with the mahadasha and antardasha containing the instant as the path.
    /// When the engine withheld them (no published ascendant or a withheld graha) its own gap explains why.</summary>
    private static (IReadOnlyList<KundaliDasha> Periods, IReadOnlyList<KundaliDasha> Path) BuildChara(
        KundaliEngineDashaTimeline timeline, List<KundaliUnsupportedField> gaps)
    {
        if (timeline.CharaSignPeriods is not { Count: > 0 } chara)
        {
            if (!gaps.Any(gap => gap.Path == DashaPath.Chara))
                gaps.Add(new KundaliUnsupportedField(DashaPath.Chara, KundaliUnsupportedReasons.UnvalidatedReference));
            gaps.Add(new KundaliUnsupportedField(DashaPath.Mahadashas, KundaliUnsupportedReasons.UnvalidatedReference));
            gaps.Add(new KundaliUnsupportedField(DashaPath.PeriodPath, KundaliUnsupportedReasons.UnvalidatedReference));
            return ([], []);
        }

        var periods = chara
            .Select(period => new KundaliDasha(period.Sign, "Mahadasha", period.StartUtc, period.EndUtc))
            .ToArray();
        return (periods, (timeline.CharaPeriodPath ?? [])
            .Select(level => new KundaliDasha(level.Lord, level.Level, level.StartUtc, level.EndUtc))
            .ToArray());
    }

    public async Task<KundaliChartsSection> GetChartsAsync(ClaimsPrincipal user, Guid profileId, int divisional,
        CancellationToken token)
    {
        // Rejected here rather than in the controller so the rule has one home, and rejected rather than approximated:
        // a wrong divisional sign is indistinguishable from a right one once it leaves this method.
        if (!KundaliCapabilities.IsSupportedDivisional(divisional) &&
            !KundaliCapabilities.IsProvisionalDivisional(divisional))
        {
            throw new ValidationException(
                "Unknown divisional chart. See the capabilities endpoint for the supported divisions.");
        }

        // A division the engine supports but the UI schema cannot name is refused the same way as an unknown one - a
        // 400, not a 500 from the serialiser and never a guess at a neighbour (api#323). Every Shodashvarga is named
        // today; the guard stays so a future division cannot reach the serialiser before the schema names it.
        if (!KundaliCapabilities.IsNamedDivisional(divisional))
        {
            throw new ValidationException(
                "Unsupported divisional chart: this division has no name in the response contract. " +
                "See the capabilities endpoint for the servable divisions.");
        }

        var display = await ReadOwnedDisplayAsync(user, profileId, token);
        var metadata = await metadataReader.GetAsync(user, token);

        var engine = calculationEngine.Calculate(new KundaliEngineInput(
            display.BirthDate, display.BirthTimeMode, display.BirthTime, display.Latitude, display.Longitude,
            display.TimezoneId, metadata.Ayanamsa));

        return BuildChart(divisional, engine);
    }

    /// <summary>
    /// Shodashvarga: the sixteen vargas of BPHS ch. 6 for an owned profile, from ONE engine run, each built exactly as
    /// the single-chart endpoint builds it - so a varga here can never disagree with the same varga there, and each
    /// keeps its own precision (D60 stays provisional on its own entry).
    /// </summary>
    public async Task<KundaliVargasSection> GetVargasAsync(ClaimsPrincipal user, Guid profileId,
        CancellationToken token)
    {
        var display = await ReadOwnedDisplayAsync(user, profileId, token);
        var metadata = await metadataReader.GetAsync(user, token);

        var engine = calculationEngine.Calculate(new KundaliEngineInput(
            display.BirthDate, display.BirthTimeMode, display.BirthTime, display.Latitude, display.Longitude,
            display.TimezoneId, metadata.Ayanamsa));

        return new KundaliVargasSection(KundaliCapabilities.ShodashvargaCharts
            .Select(divisional => BuildChart(divisional, engine))
            .ToArray());
    }

    /// <summary>One divisional chart from an engine result: precision first, then placements only when it allows.</summary>
    private KundaliChartsSection BuildChart(int divisional, KundaliEngineResult engine)
    {
        // Status and reason must agree: both describe the same fact. The chart is published as validated when the
        // luminaries it is anchored on are published; every other graha is placed only when the engine published it
        // through its reference gate, so a withheld graha is absent from the chart rather than guessed. Emitting status
        // "unvalidated-reference" beside reason "requires-exact-birth-time" made the two fields contradict (#113).
        var precision = engine.SiderealSunLongitude is not null && engine.SiderealMoonLongitude is not null
            ? new KundaliChartPrecision(ValidatedStatus, null)
            : new KundaliChartPrecision(UnvalidatedReferenceStatus,
                KundaliUnsupportedReasons.UnvalidatedReference);

        // A division with no mapping rule in the calculation project is refused there rather than approximated, so the
        // honest answer is an unplaced chart that says the engine cannot produce this division's signs (never a 500).
        if (!divisionalMapper.IsImplemented(divisional))
            precision = new KundaliChartPrecision(UnvalidatedReferenceStatus,
                KundaliUnsupportedReasons.EngineUnavailable);
        // A division the capability boundary lists as provisional (D60) is placed by its classical rule but never
        // presented as definitive: its cut is narrower than the position accuracy budget (ADR-0016 section 3).
        else if (precision.Status == ValidatedStatus && KundaliCapabilities.IsProvisionalDivisional(divisional))
            precision = new KundaliChartPrecision(ProvisionalStatus, KundaliUnsupportedReasons.ProvisionalDivisional);

        var placed = precision.Status is ValidatedStatus or ProvisionalStatus;
        return new KundaliChartsSection(
            divisional,
            DivisionalMethodName(divisional),
            placed ? BuildHouses(divisional, engine) : [],
            precision,
            placed ? AscendantSignIn(divisional, engine) : null);
    }

    /// <summary>
    /// The Lagna's sign in this divisional, so a chart can mark the first house and count the others from it. Absent
    /// when the engine withheld the ascendant, and for a provisional division: D60 needs an arc-second Lagna that this
    /// provider set does not reach, so a D60 Lagna would be a guess (ADR-0016 section 3).
    /// </summary>
    private string? AscendantSignIn(int divisional, KundaliEngineResult engine) =>
        engine.SiderealAscendantLongitude is { } ascendant && !KundaliCapabilities.IsProvisionalDivisional(divisional)
            ? KundaliSigns.NameOf(divisionalMapper.SignIn(divisional, ascendant))
            : null;

    /// <summary>Builds the twelve sign houses and places every graha the engine published.</summary>
    private IReadOnlyList<KundaliChartHouse> BuildHouses(int divisional, KundaliEngineResult engine)
    {
        var placements = NatalGrahaPlacements.From(engine).Published
            .Select(graha => new KundaliChartPlacement(graha.Name,
                KundaliSigns.NameOf(divisionalMapper.SignIn(divisional, graha.Longitude)),
                NatalGrahaPlacements.DegreeWithinSign(graha.Longitude)))
            .ToArray();

        // Every sign appears exactly once, even when empty: a chart with missing houses is not a chart, and a client
        // should not have to synthesise them.
        return KundaliSigns.All
            .Select(sign => new KundaliChartHouse(sign,
                placements.Where(placement => placement.Sign == sign).ToArray()))
            .ToArray();
    }

    private const string ValidatedStatus = "validated";
    private const string UnvalidatedReferenceStatus = "unvalidated-reference";
    private const string ProvisionalStatus = "provisional";

    private static string DivisionalMethodName(int divisional) => divisional switch
    {
        1 => "Rasi",
        2 => "Hora",
        3 => "Drekkana",
        7 => "Saptamsa",
        9 => "Navamsa",
        10 => "Dasamsa",
        12 => "Dwadasamsa",
        30 => "Trimsamsa",
        60 => "Shashtiamsa",
        4 => "Chaturthamsa",
        16 => "Shodasamsa",
        20 => "Vimsamsa",
        24 => "Chaturvimsamsa",
        27 => "Saptavimsamsa",
        40 => "Khavedamsa",
        45 => "Akshavedamsa",
        _ => $"D{divisional}"
    };


    private static KundaliDasha ToDasha(KundaliEngineDasha period) =>

        new(period.Lord, "Mahadasha", period.StartUtc, period.EndUtc);


    /// <summary>
    /// The mahadasha containing now, or null when the engine supplied no sequence.
    /// </summary>
    /// <remarks>
    /// <para>An engine that withheld the sequence has already recorded its own reason code, so this adds nothing -
    /// duplicating the reason here would make the same gap appear twice with potentially different wording.</para>
    /// <para>When the sequence exists but now falls outside it, that is reported as its own gap rather than
    /// silently returning null: the caller must be able to tell "no dasha for this moment" from "no dashas at
    /// all".</para>
    /// </remarks>
    private KundaliDasha? CurrentDashaOf(KundaliEngineResult engine, List<KundaliUnsupportedField> unsupported)
    {
        if (engine.VimshottariMahadashas is not { Count: > 0 } periods)
            return null;

        var now = clock.GetUtcNow();

        // Half-open [start, end): consecutive periods share a boundary, and the boundary belongs to the later one, so
        // no instant is ever claimed by two dashas.
        foreach (var period in periods)
        {
            if (now >= period.StartUtc && now < period.EndUtc)
                return new KundaliDasha(period.Lord, "Mahadasha", period.StartUtc, period.EndUtc);
        }

        // Reached only with a sequence in hand: the chain was computed, but this instant falls outside it. That is not
        // birth-time uncertainty - an inexact birth time withholds the whole sequence upstream - and it is not an
        // unvalidated reference either, because the numbers are the engine's own. It is a range fact, stated as such.
        AddUnsupported(unsupported, nameof(KundaliOverview.CurrentDasha),
            KundaliUnsupportedReasons.OutsideDashaSpan);
        return null;
    }
    /// <summary>Maps the profile's stored time mode to the wire modes, and carries the window only for a range.
    /// Absence is the contract, so nothing is ever substituted for a missing time.</summary>
    private static KundaliBirthDetails ToBirthDetails(KundaliProfileDisplay display) =>
        display.BirthTimeMode switch
        {
            BirthTimeMode.Known => new KundaliBirthDetails(display.Name, display.BirthDate,
                KundaliBirthTimeMode.Exact, display.BirthTime, null, null, display.PlaceName, display.Latitude,
                display.Longitude, display.TimezoneId),
            BirthTimeMode.Approximate => new KundaliBirthDetails(display.Name, display.BirthDate,
                KundaliBirthTimeMode.Approximate, null, display.BirthTimeFrom, display.BirthTimeTo, display.PlaceName,
                display.Latitude, display.Longitude, display.TimezoneId),
            _ => new KundaliBirthDetails(display.Name, display.BirthDate, KundaliBirthTimeMode.Unknown, null, null,
                null, display.PlaceName, display.Latitude, display.Longitude, display.TimezoneId)
        };

    private static void AddUnsupported(List<KundaliUnsupportedField> target, string path, string reason) =>
        target.Add(new KundaliUnsupportedField(path, reason));

    /// <summary>
    /// KUN-15: compares two owned profiles with Ashtakoota.
    /// </summary>
    /// <remarks>
    /// <para><b>Order independence is proved, not assumed.</b> <paramref name="profileIdA"/> and
    /// <paramref name="profileIdB"/> are sorted ordinally into a canonical pair BEFORE anything is computed, so A-to-B
    /// and B-to-A produce the same pairKey, the same stored row and the same scores. Sorting at the edge is what makes
    /// the cache identity a function of the pair rather than of the request.</para>
    /// <para><b>Ownership is read per side.</b> Each profile is read as the authenticated principal, so a foreign id
    /// fails identically to a missing one. Neither id is trusted from the path, and no owner id is accepted from the
    /// client.</para>
    /// <para><b>The threshold is absent.</b> This returns a score and never a verdict. See
    /// <see cref="KundaliAshtakootaComparison"/> - the shape has no field a "match" judgement could occupy, which is a
    /// stronger guarantee than an unwritten convention.</para>
    /// </remarks>
    public async Task<KundaliAshtakootaComparison> CompareAsync(ClaimsPrincipal user, Guid profileIdA,
        Guid profileIdB, Guid? bride, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(user);

        if (profileIdA == profileIdB)
            throw new ValidationException(KundaliComparisonErrorCodes.SameProfile);
        if (bride is { } named && named != profileIdA && named != profileIdB)
            throw new ValidationException(KundaliComparisonErrorCodes.BrideNotInPair);

        var accountId = await profiles.GetRegisteredAccountIdAsync(user, token);

        // Canonical order first: everything downstream - pairKey, storage, the response's A/B labelling - depends on
        // this, so it happens before a single profile read.
        var (firstId, secondId) = profileIdA.CompareTo(profileIdB) <= 0
            ? (profileIdA, profileIdB)
            : (profileIdB, profileIdA);

        var first = await ReadOwnedSnapshotAsync(user, firstId, token);
        var second = await ReadOwnedSnapshotAsync(user, secondId, token);
        var metadata = await metadataReader.GetAsync(user, token);

        var pairKey = PairKey(firstId, secondId);

        // Roles are part of the result, so they are part of the stored identity: the bride side ("A" is the lower id)
        // is appended to the rules version the row is keyed by. The pair key itself stays order-independent.
        var brideSide = bride is not { } b ? null : b == firstId ? "A" : "B";
        var roles = bride is { } r ? new KundaliComparisonRoles(r, r == firstId ? secondId : firstId) : null;
        var storedVersion = $"{AshtakootaRulesVersion}/bride-{brideSide ?? "none"}";

        var cached = await repository.GetComparisonAsync(accountId, pairKey, first.ProfileRevision,
            second.ProfileRevision, storedVersion, token);
        if (cached is not null)
            return Deserialize(cached.PayloadJson);

        var sideA = MoonSideOf(first, metadata.Ayanamsa);
        var sideB = MoonSideOf(second, metadata.Ayanamsa);
        var assessment = ashtakootaRules.Assess(sideA, sideB, brideSide);

        var categories = assessment.Categories
            .Select(category => new KundaliAshtakootaCategory(category.Code, DisplayName(category.Code),
                category.Maximum, category.Score, category.Reason, category.Side, category.Note))
            .ToArray();

        var scoredMaximum = assessment.Categories.Where(category => category.IsScored)
            .Sum(category => category.Maximum);

        var comparison = new KundaliAshtakootaComparison(
            pairKey,
            new KundaliComparisonSide(firstId, first.ProfileRevision),
            new KundaliComparisonSide(secondId, second.ProfileRevision),
            categories,
            assessment.ScoredTotal,
            // Never null, and 0 when nothing was scored: a caller that receives 0 can tell "nothing scored" from
            // "36 points available and none earned" by looking at Certainty, rather than by inferring from absence.
            scoredMaximum,
            AshtakootaShape.MaximumTotal,
            assessment.Certainty,
            ManglikFor(first, second, metadata.Ayanamsa),
            AshtakootaRulesVersion,
            roles);

        await repository.StoreComparisonAsync(accountId, new KundaliStoredComparison(pairKey, firstId, secondId,
            first.ProfileRevision, second.ProfileRevision, storedVersion, Serialize(comparison)), token);

        return await UnlessDeletedAsync(user, accountId, comparison, firstId, secondId);
    }

    /// <summary>The Ashtakoota rule version, taken from the engine so the stored identity tracks the tables.</summary>
    private string AshtakootaRulesVersion => ashtakootaRules.RulesVersion;

    /// <summary>Order-independent pair identity: both ids sorted ordinally and joined.</summary>
    private static string PairKey(Guid first, Guid second) =>
        string.Join(':', first.ToString("D"), second.ToString("D"));

    /// <summary>
    /// The Moon's sign and nakshatra for one side, or an unavailable side carrying the reason.
    /// </summary>
    /// <remarks>
    /// The engine withholds a Moon position when the birth time is not exactly known, and Ashtakoota cannot invent one.
    /// That absence is propagated with its own reason instead of being converted into index 0, which would silently be
    /// Aries and Ashwini - a real-looking score for a Moon nobody measured.
    /// </remarks>
    private AshtakootaSide MoonSideOf(KundaliInputSnapshot snapshot, string ayanamsa)
    {
        if (snapshot.BirthTimeMode != BirthTimeMode.Known || snapshot.BirthTime is null)
            return AshtakootaSide.Unavailable(AshtakootaReasons.BirthTimeUnknown);

        try
        {
            var calculation = calculationEngine.Calculate(new KundaliEngineInput(snapshot.DateOfBirth,
                snapshot.BirthTimeMode, snapshot.BirthTime, snapshot.Latitude, snapshot.Longitude,
                snapshot.TimezoneId, ayanamsa));

            if (calculation.SiderealMoonLongitude is not { } moon)
                return AshtakootaSide.Unavailable(AshtakootaReasons.MoonPositionUnavailable);

            var signIndex = (int)(moon / 30.0) % 12;
            var nakshatraIndex = (int)(moon / (360.0 / 27.0)) % 27;
            return AshtakootaSide.Of(signIndex, nakshatraIndex, moon - (signIndex * 30.0));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A calculation failure for one side must not fail the comparison: the other seven categories that do not
            // depend on that side's Moon are still answerable, and a partial comparison with a reason is more useful
            // than a 500. The reason is recorded per category by the engine.
            return AshtakootaSide.Unavailable(AshtakootaReasons.MoonPositionUnavailable);
        }
    }

    /// <summary>
    /// The Manglik comparison for the two profiles.
    /// </summary>
    /// <remarks>
    /// Reported per side with a status, never as a combined verdict. Manglik is an assessment of each chart; whether two
    /// Mangliks "cancel" is an interpretation the owner has not approved as API output, so no such field exists here.
    /// </remarks>
    private KundaliManglikComparison ManglikFor(KundaliInputSnapshot first, KundaliInputSnapshot second,
        string ayanamsa) =>
        new(ManglikStatusOf(first, ayanamsa), ManglikStatusOf(second, ayanamsa),
            "Manglik status is reported per profile. No combined compatibility verdict is inferred from it.");

    private string ManglikStatusOf(KundaliInputSnapshot snapshot, string ayanamsa)
    {
        if (snapshot.BirthTimeMode != BirthTimeMode.Known || snapshot.BirthTime is null)
            return "indeterminate";

        try
        {
            var calculation = calculationEngine.Calculate(new KundaliEngineInput(snapshot.DateOfBirth,
                snapshot.BirthTimeMode, snapshot.BirthTime, snapshot.Latitude, snapshot.Longitude,
                snapshot.TimezoneId, ayanamsa));
            // The side's status is the yoga catalogue's own Manglik verdict (satisfied, not-satisfied or
            // indeterminate), so the comparison and the yogas section can never disagree about one chart.
            var evaluation = yogaRules.Evaluate(BuildSignByGraha(calculation), BuildLongitudeByGraha(calculation));
            return evaluation.Evaluated.Concat(evaluation.NotEvaluated)
                .FirstOrDefault(result => result.Code == ManglikCode)?.Status ?? "indeterminate";
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return "indeterminate";
        }
    }

    /// <summary>Display name for a koota code. Falls back to the code so a new koota is never rendered blank.</summary>
    private static string DisplayName(string code) => code switch
    {
        "GrahaMaitri" => "Graha Maitri",
        _ => code
    };

    private static string Serialize(KundaliAshtakootaComparison comparison) =>
        System.Text.Json.JsonSerializer.Serialize(comparison,
            new System.Text.Json.JsonSerializerOptions
            {
                PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase
            });

    private static KundaliAshtakootaComparison Deserialize(string payload) =>
        System.Text.Json.JsonSerializer.Deserialize<KundaliAshtakootaComparison>(payload,
            new System.Text.Json.JsonSerializerOptions
            {
                PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase
            }) ?? throw new InvalidOperationException("A stored comparison payload was empty or invalid.");

    private async Task<KundaliProfileDisplay> ReadOwnedDisplayAsync(ClaimsPrincipal user, Guid profileId,
        CancellationToken token)
    {
        if (profileId == Guid.Empty) throw new ResourceNotFoundException(KundaliErrors.ProfileNotFound);
        return await profiles.GetDisplayAsync(user, profileId, token)
            ?? throw new ResourceNotFoundException(KundaliErrors.ProfileNotFound);
    }


    private async Task<KundaliInputSnapshot> ReadOwnedSnapshotAsync(ClaimsPrincipal user, Guid profileId,
        CancellationToken token)
    {
        if (profileId == Guid.Empty) throw new ResourceNotFoundException(KundaliErrors.ProfileNotFound);
        return await profiles.GetSnapshotAsync(user, profileId, token)
            ?? throw new ResourceNotFoundException(KundaliErrors.ProfileNotFound);
    }

    /// <summary>
    /// Every independently versioned rule set that can change a published number. The cache key binds all of them, so
    /// a rule change can never be served from a result computed under the previous rules.
    /// </summary>
    /// <remarks>Static and taking the Ashtakavarga version explicitly, so the same list is used on the read path (which
    /// has the registered rules) and in <c>Stamped</c> (which only has the stored provenance). Two ways of building this
    /// list is how the two would silently diverge.</remarks>
    /// <remarks>
    /// Every independently versioned rule set that can change a published number must appear here. Shadbala carries its
    /// own component/threshold rule set (KUN-12), so omitting it would let a Shadbala rule change reuse a cached strength
    /// computed under the old rules - the same staleness the Ashtakavarga entry exists to prevent.
    /// </remarks>
    private static IReadOnlyList<string> RuleSetVersions(KundaliProvenance provenance, string ashtakavargaRulesVersion,
        string shadbalaRulesVersion, string yogaRulesVersion) =>
        [provenance.RuleSetVersion, ashtakavargaRulesVersion, shadbalaRulesVersion, yogaRulesVersion,
            AyanamsaRulesVersion];

    /// <summary>Since version 1 every section is calculated in the account's ayanamsa (stored raman/KP results were Lahiri
    /// numbers); since version 2 true-chitra is calculated from Spica instead of as Lahiri.</summary>
    private const string AyanamsaRulesVersion = "ayanamsa-setting-2";

    private async Task<KundaliProvenance> BuildProvenanceAsync(ClaimsPrincipal user, CancellationToken token)
    {
        var provenance = new KundaliProvenance(versions.Engine, versions.Ephemeris, versions.RuleSet,
            versions.TimezoneData, await profiles.GetAyanamsaAsync(user, token));
        validator.ValidateProvenance(provenance);
        return provenance;
    }

    /// <summary>A profile with no Kundali yet is a valid, empty state, not an error: the module shell uses it to
    /// render "not generated yet" rather than a failure.</summary>
    private const double NakshatraSpan = 360.0 / 27;

    private static readonly string[] NakshatraNames =
    [
        "Ashwini", "Bharani", "Krittika", "Rohini", "Mrigashira", "Ardra", "Punarvasu", "Pushya", "Ashlesha",
        "Magha", "Purva Phalguni", "Uttara Phalguni", "Hasta", "Chitra", "Swati", "Vishakha", "Anuradha", "Jyeshtha",
        "Mula", "Purva Ashadha", "Uttara Ashadha", "Shravana", "Dhanishta", "Shatabhisha", "Purva Bhadrapada",
        "Uttara Bhadrapada", "Revati"
    ];

    public async Task<KundaliPlanetsSection> GetPlanetsAsync(ClaimsPrincipal user, Guid profileId,
        CancellationToken token)
    {
        var display = await ReadOwnedDisplayAsync(user, profileId, token);
        var metadata = await metadataReader.GetAsync(user, token);

        var engine = calculationEngine.Calculate(new KundaliEngineInput(
            display.BirthDate, display.BirthTimeMode, display.BirthTime, display.Latitude, display.Longitude,
            display.TimezoneId, metadata.Ayanamsa));

        var unsupported = new List<KundaliUnsupportedField>();

        // Every graha the engine published is placed; every graha it withheld is named with the engine's reason. The
        // rules exist for all nine, so stating both lets a caller tell "we cannot compute this" from "not for your
        // chart yet".
        var (published, withheld) = NatalGrahaPlacements.From(engine);
        foreach (var graha in withheld)
            unsupported.Add(new KundaliUnsupportedField($"Planets.{graha.Name}", graha.Reason));

        var sun = published.FirstOrDefault(graha => graha.Name == "Sun");
        // Houses are whole signs counted from the published ascendant; without one, house stays null.
        var ascendantSign = engine.SiderealAscendantLongitude is { } lagna ? SignOfLongitude(lagna) : (int?)null;
        var planets = published.Select(graha => BuildPlanet(graha, sun, ascendantSign, published)).ToArray();

        // With no positions at all, retrograde state and combustion are not "false" - they are unknown. Reporting
        // false would be a factual claim the engine cannot support.
        if (planets.Length == 0)
        {
            // Neither is a birth-time problem. Retrograde is a derivative of a position, and combustion needs the
            // Sun's and the planet's longitudes; with no published positions there is nothing to derive either from.
            // The cause is the withheld reference, so that is what the reader is told - pointing at a birth time that
            // may already be correct sends them to fix the wrong input.
            unsupported.Add(new KundaliUnsupportedField("Planets.Retrograde",
                KundaliUnsupportedReasons.UnvalidatedReference));
            unsupported.Add(new KundaliUnsupportedField("Planets.Combust",
                KundaliUnsupportedReasons.UnvalidatedReference));
            unsupported.Add(new KundaliUnsupportedField("Planets.House",
                KundaliUnsupportedReasons.UnvalidatedReference));
        }

        return new KundaliPlanetsSection(
            metadata.HouseSystem,
            metadata.AspectMethod,
            new KundaliRuleCapabilities(
                dignityRules.DignityStates,
                ["Parashari-WholeSign"],
                published.Select(graha => graha.Name).ToArray(),
                withheld.Select(graha => graha.Name).ToArray()),
            planets,
            unsupported)
        {
            Ascendant = engine.SiderealAscendantLongitude is { } ascendant ? LagnaDetailOf(ascendant) : null
        };
    }

    /// <summary>
    /// One placement. Dignity is computed from the rule, not looked up; the values the rules need but the engine
    /// cannot supply (house, and motion when the provider stated none) stay null rather than defaulting to a plausible
    /// false.
    /// </summary>
    private KundaliPlanetDetail BuildPlanet(NatalGraha graha, NatalGraha? sun, int? ascendantSign,
        IReadOnlyList<NatalGraha> published)
    {
        var longitude = graha.Longitude;
        var signIndex = (int)Math.Floor(longitude / 30.0) % 12;
        var aspectedSigns = dignityRules.AspectedSigns(graha.Name, signIndex);
        var others = published.Where(other => other.Name != graha.Name).ToArray();

        // Aspects are emitted as the signs this planet projects onto; resolving a sign to occupant bodies is a
        // different question that needs those bodies' positions.
        var aspects = dignityRules.AspectedSigns(graha.Name, signIndex)
            .Select(sign => new KundaliPlanetAspect(KundaliSigns.NameOf(sign), "Parashari-WholeSign"))
            .ToArray();

        // Nakshatra and pada follow from the sidereal longitude alone: 27 equal arcs of 13°20', each in four padas.
        var nakshatraIndex = (int)Math.Floor(longitude / NakshatraSpan) % 27;
        var pada = (int)Math.Floor((longitude % NakshatraSpan) / (NakshatraSpan / 4)) + 1;

        return new KundaliPlanetDetail(
            graha.Name,
            longitude,
            KundaliSigns.NameOf(signIndex),
            NatalGrahaPlacements.DegreeWithinSign(longitude),
            NakshatraNames[nakshatraIndex],
            pada,
            ascendantSign is { } lagnaSign ? WholeSignHouse(signIndex, lagnaSign) : null,
            graha.Retrograde,
            Combustion(graha, sun),
            dignityRules.DignityOf(graha.Name, longitude),
            aspects)
        {
            SignLord = KundaliLordships.SignRuler(signIndex),
            NakshatraLord = KundaliLordships.NakshatraLord(nakshatraIndex),
            LordOfHouses = ascendantSign is { } lordFrom ? KundaliLordships.HousesLordedBy(graha.Name, lordFrom) : null,
            AspectedHouses = ascendantSign is { } aspectFrom
                ? dignityRules.AspectedSigns(graha.Name, signIndex)
                    .Select(sign => WholeSignHouse(sign, aspectFrom)).Order().ToArray()
                : null,
            // In house order counted from the planet (its 3rd before its 7th), so "aspects X" reads like the rule.
            AspectedSigns = aspectedSigns
                .OrderBy(sign => (sign - signIndex + 12) % 12)
                .Select(KundaliSigns.NameOf)
                .ToArray(),
            AspectedBy = others
                .Where(other => dignityRules.AspectedSigns(other.Name, SignOfLongitude(other.Longitude))
                    .Contains(signIndex))
                .Select(other => other.Name)
                .ToArray(),
            Conjunctions = others
                .Where(other => SignOfLongitude(other.Longitude) == signIndex)
                .Select(other => other.Name)
                .ToArray(),
            SunDistance = sun is not null && graha.Name != "Sun"
                ? Math.Round(AngularSeparation(longitude, sun.Longitude), 4)
                : null,
            CombustionOrb = sun is not null && graha.Retrograde is { } motion
                ? dignityRules.CombustionOrb(graha.Name, motion)
                : null,
            SignLordRelation = SignLordRelationOf(graha.Name, signIndex, published)
        };
    }

    /// <summary>
    /// A graha's natural, temporal and compound relationship towards the lord of the sign it occupies (BPHS 3.55-58, the
    /// same rules as the friendship section). Null in its own sign, for a pair the rules do not cover (the nodes), or
    /// when the lord has no published position (the temporal part needs it).
    /// </summary>
    private KundaliSignLordRelation? SignLordRelationOf(string planet, int signIndex,
        IReadOnlyList<NatalGraha> published)
    {
        var lord = KundaliLordships.SignRuler(signIndex);
        if (lord == planet || published.FirstOrDefault(graha => graha.Name == lord) is not { } placedLord)
            return null;
        if (dignityRules.NaturalRelationship(planet, lord) is not { } natural
            || dignityRules.TemporalRelationship(signIndex, SignOfLongitude(placedLord.Longitude)) is not { } temporal)
            return null;

        return new KundaliSignLordRelation(
            natural switch { > 0 => "friend", < 0 => "enemy", _ => "neutral" },
            temporal > 0 ? "friend" : "enemy",
            (natural + temporal) switch
            {
                >= 2 => "great-friend", 1 => "friend", 0 => "neutral", -1 => "enemy", _ => "great-enemy"
            });
    }

    /// <summary>Shortest angular separation of two longitudes, degrees [0, 180].</summary>
    private static double AngularSeparation(double first, double second)
    {
        var raw = Math.Abs(((first % 360.0) + 360.0) % 360.0 - (((second % 360.0) + 360.0) % 360.0));
        return raw > 180.0 ? 360.0 - raw : raw;
    }

    /// <summary>The Lagna's planet-table row, from the published sidereal ascendant.</summary>
    private static KundaliLagnaDetail LagnaDetailOf(double longitude)
    {
        var sign = SignOfLongitude(longitude);
        var nakshatra = (int)Math.Floor(longitude / NakshatraSpan) % 27;
        var pada = (int)Math.Floor((longitude % NakshatraSpan) / (NakshatraSpan / 4)) + 1;
        return new KundaliLagnaDetail(longitude, KundaliSigns.NameOf(sign),
            NatalGrahaPlacements.DegreeWithinSign(longitude), NakshatraNames[nakshatra], pada,
            KundaliLordships.SignRuler(sign), KundaliLordships.NakshatraLord(nakshatra));
    }

    /// <summary>
    /// Combustion against the published Sun. Evaluated only when both positions are published and the graha's motion
    /// is known - Mercury's and Venus's orbs narrow when retrograde, so an unknown motion is an unknown verdict, and the
    /// rule is applied uniformly rather than for some grahas only. The orb table and its source live with the rule.
    /// </summary>
    private bool? Combustion(NatalGraha graha, NatalGraha? sun) =>
        sun is not null && graha.Retrograde is { } retrograde
            ? dignityRules.IsCombust(graha.Name, graha.Longitude, sun.Longitude, retrograde)
            : null;

    /// <summary>
    /// KUN-13 transit section. The reference instant is resolved once and echoed, so the caller never has to assume
    /// which instant produced the answer.
    /// </summary>
    public async Task<KundaliTransitsSection> GetTransitsAsync(ClaimsPrincipal user, Guid profileId,
        DateTimeOffset? at, string? timezone, CancellationToken token)
    {
        var display = await ReadOwnedDisplayAsync(user, profileId, token);
        var metadata = await metadataReader.GetAsync(user, token);

        // An unknown zone is rejected, never quietly replaced by the profile's: the caller asked for a display zone,
        // and answering in a different one would mislabel every instant in the response.
        var displayTimezone = timezone ?? display.TimezoneId;
        if (!ZoneIsResolvable(displayTimezone))
            throw new ValidationException(KundaliErrors.InvalidTimezone);

        var unsupported = new List<KundaliUnsupportedField>();

        // Transit positions are computed for the reference instant, not for the birth instant. Reusing the natal
        // engine call would answer a different question.
        var input = new KundaliEngineInput(display.BirthDate, display.BirthTimeMode, display.BirthTime,
            display.Latitude, display.Longitude, display.TimezoneId, metadata.Ayanamsa);
        var (computedAt, transits) = at is { } asked
            ? (clock.GetUtcNow(), calculationEngine.CalculateTransits(new KundaliTransitQuery(input, asked, displayTimezone)))
            : await CurrentTransitsAsync(input, metadata.Ayanamsa, displayTimezone, token);
        var referenceInstant = at ?? computedAt;

        foreach (var gap in transits.Gaps)
            AddUnsupported(unsupported, gap.Path, gap.Reason);

        // Longitude and motion come from the engine. A null here means the engine WITHHELD the position - the gap
        // list already names why, and the loop above turned it into an unsupported entry. Nothing is invented to
        // fill the hole and nothing is dropped silently: a nullable field with a constant null producer is
        // indistinguishable from a genuine engine gap, which is the defect these lines used to create.
        var saturn = new KundaliTransitGraha("Saturn", transits.SaturnSign, transits.SaturnLongitude,
            transits.SaturnIsRetrograde, transits.SaturnWindows.Select(ToWindow).ToArray());
        var jupiter = new KundaliTransitGraha("Jupiter", transits.JupiterSign, transits.JupiterLongitude,
            transits.JupiterIsRetrograde, transits.JupiterWindows.Select(ToWindow).ToArray());

        KundaliSadeSati? sadeSati = null;
        if (transits.SadeSati is { } interval)
        {
            var phase = interval.Phases.FirstOrDefault(candidate =>
                candidate.StartUtc <= referenceInstant && referenceInstant < candidate.EndUtc);
            sadeSati = new KundaliSadeSati(
                phase?.Phase ?? NextPhaseName(interval, referenceInstant),
                Active: phase is not null,
                interval.MoonSign,
                interval.StartUtc,
                interval.EndUtc,
                interval.IsPartial,
                interval.Phases.Select(candidate => new KundaliSadeSatiPhase(candidate.Phase, candidate.Sign,
                    candidate.StartUtc, candidate.EndUtc)).ToArray());

            // Before the first phase begins there is nothing active to report, and saying so is not a gap in the
            // calculation - the engine knows when it starts. Reported only when the whole interval is in the future.
            if (phase is null && interval.StartUtc > referenceInstant)
                AddUnsupported(unsupported, $"{nameof(KundaliTransitsSection.SadeSati)}.Active",
                    KundaliUnsupportedReasons.NotYetActive);
        }
        else
        {
            AddUnsupported(unsupported, nameof(KundaliTransitsSection.SadeSati),
                KundaliUnsupportedReasons.NoIntervalInSpan);
        }

        // Dated near-term events: the first ingress of each slow graha after the reference instant. An event list that
        // included the past would make an "upcoming" alert feed depend on how far back it looked.
        var dated = new List<KundaliDatedTransit>(2);
        AddNextIngress(dated, transits.SaturnWindows, "Saturn", KundaliAlertEventTypes.SaturnIngress, referenceInstant);
        AddNextIngress(dated, transits.JupiterWindows, "Jupiter", KundaliAlertEventTypes.JupiterIngress, referenceInstant);

        return new KundaliTransitsSection(referenceInstant, displayTimezone, computedAt,
            computedAt.Add(TransitFreshnessFor), saturn, jupiter, sadeSati, dated, unsupported);
    }

    /// <summary>
    /// The transits of "now", reused for as long as the response says they are valid. The ingress search is by far the
    /// slowest calculation of the module and its answer is the same for everyone with the same ayanamsa and Moon sign.
    /// The instant is kept with the answer, so a reused one still states when it was computed.
    /// </summary>
    private async Task<(DateTimeOffset ComputedAt, KundaliEngineTransits Transits)> CurrentTransitsAsync(
        KundaliEngineInput input, string ayanamsa, string displayTimezone, CancellationToken token)
    {
        var now = clock.GetUtcNow();
        var moon = calculationEngine.Calculate(input).SiderealMoonLongitude;
        var key = KundaliCacheKeys.CurrentTransits(new KundaliProvenance(versions.Engine, versions.Ephemeris,
                $"{versions.RuleSet},{AyanamsaRulesVersion}", versions.TimezoneData, ayanamsa),
            moon is { } longitude ? (int)Math.Floor((longitude % 360 + 360) % 360 / 30) % 12 : null);

        if (await ReadCacheAsync<CachedTransits>(key, token) is { } cached && now < cached.ComputedAt + TransitFreshnessFor)
            return (cached.ComputedAt, cached.Transits);

        var transits = calculationEngine.CalculateTransits(new KundaliTransitQuery(input, now, displayTimezone));
        // An answer with a withheld position is not kept, so one bad moment is not shown to everyone for half an hour.
        if (transits.Gaps.All(gap => gap.Reason != KundaliEngineReasons.UnvalidatedReference))
            await WriteCacheAsync(key, new CachedTransits(now, transits), now + TransitFreshnessFor, token);
        return (now, transits);
    }

    internal sealed record CachedTransits(DateTimeOffset ComputedAt, KundaliEngineTransits Transits);

    public async Task<IReadOnlyList<KundaliAlertPreference>> GetAlertsAsync(ClaimsPrincipal user, Guid profileId,
        CancellationToken token)
    {
        var accountId = await profiles.GetRegisteredAccountIdAsync(user, token);
        _ = await ReadOwnedSnapshotAsync(user, profileId, token);
        return await alerts.GetAsync(accountId, profileId, token);
    }

    public async Task<IReadOnlyList<KundaliAlertPreference>> GrantAlertsAsync(ClaimsPrincipal user, Guid profileId,
        IReadOnlyList<string> eventTypes, string channel, CancellationToken token)
    {
        var accountId = await profiles.GetRegisteredAccountIdAsync(user, token);

        // Consent is only meaningful for a profile that exists and is owned: a subscription for a deleted profile
        // would be a queued email about nothing, and the ownership read is what proves the profile is real.
        _ = await ReadOwnedSnapshotAsync(user, profileId, token);

        return await UnlessDeletedAsync(user, accountId,
            await alerts.GrantAsync(accountId, profileId, eventTypes, channel, token), profileId);
    }

    public async Task<int> RevokeAlertsAsync(ClaimsPrincipal user, Guid profileId, CancellationToken token)
    {
        var accountId = await profiles.GetRegisteredAccountIdAsync(user, token);

        // No ownership pre-read, for the same reason as the profile delete: the revoke is account-scoped, so a
        // foreign profile revokes nothing and reports zero - indistinguishable from a profile that never existed.
        return await alerts.RevokeAllAsync(accountId, profileId, token);
    }

    /// <summary>
    /// How long a transit answer stays useful. Thirty minutes: the slow grahas this section reports move by
    /// arcseconds over that window, so the numbers stay valid far longer, but a reader watching an ingress wants a
    /// refresh cadence closer to their session than to the astronomy.
    /// </summary>
    private static readonly TimeSpan TransitFreshnessFor = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Whether the zone id resolves in the IANA database. Checked through <see cref="TimeZoneInfo"/> rather than a
    /// NodaTime zone provider so the Business layer keeps its existing dependency set; both use the same tz database
    /// on Linux, and the calculation engine resolves the birth zone through NodaTime, so an id that passes here and
    /// fails there would surface as an engine error, not a wrong time.
    /// </summary>
    private static bool ZoneIsResolvable(string timezone)
    {
        if (string.IsNullOrWhiteSpace(timezone))
            return false;

        try
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(timezone);
            return true;
        }
        catch (TimeZoneNotFoundException)
        {
            return false;
        }
        catch (InvalidTimeZoneException)
        {
            return false;
        }
    }

    private static KundaliTransitWindow ToWindow(KundaliSignWindow window) =>
        new(window.Sign, window.StartUtc, window.EndUtc);

    private static string NextPhaseName(KundaliEngineSadeSati interval, DateTimeOffset at) =>
        interval.Phases.Where(phase => phase.StartUtc > at).Select(phase => phase.Phase).FirstOrDefault()
        ?? SadeSatiPhaseNames.AfterInterval;

    private static void AddNextIngress(List<KundaliDatedTransit> target, IReadOnlyList<KundaliSignWindow> windows,
        string graha, string eventType, DateTimeOffset at)
    {
        // The first window that STARTS after the reference instant. The window containing it started in the past and
        // is already reported as the current sign, so repeating it as an upcoming event would duplicate it.
        var next = windows.Where(window => window.StartUtc > at).OrderBy(window => window.StartUtc).FirstOrDefault();
        if (next is not null)
            target.Add(new KundaliDatedTransit(graha, eventType, next.Sign, next.StartUtc));
    }

    public async Task<int> DeleteForProfileAsync(ClaimsPrincipal user, Guid profileId, CancellationToken token)
    {
        var accountId = await profiles.GetRegisteredAccountIdAsync(user, token);

        // No ownership pre-read: the delete is account-scoped, so a foreign profile deletes nothing and reports zero -
        // which is the same answer as a profile that never existed. A pre-read would add a round trip and a timing
        // difference between "exists but not yours" and "does not exist".
        return await deletion.DeleteAsync(accountId, profileId, token);
    }


    public async Task<KundaliAshtakavargaSection> GetAshtakavargaAsync(ClaimsPrincipal user, Guid profileId,
        CancellationToken token)
    {
        var display = await ReadOwnedDisplayAsync(user, profileId, token);
        var metadata = await metadataReader.GetAsync(user, token);

        var engine = calculationEngine.Calculate(new KundaliEngineInput(
            display.BirthDate, display.BirthTimeMode, display.BirthTime, display.Latitude, display.Longitude,
            display.TimezoneId, metadata.Ayanamsa));

        var unsupported = new List<KundaliUnsupportedField>();

        // Ashtakavarga needs a sign position for all seven scored planets plus the ascendant. Any gap makes the whole
        // table wrong rather than partially right, so nothing is scored unless every reference is available - a
        // partial table would look complete and be silently incorrect.
        var signByReference = SignByReference(engine, unsupported);

        if (signByReference.Count < AshtakavargaScored().Count + 1)
        {
            // The cause is a withheld reference point (the ascendant or a graha), not an inexact birth time: the birth
            // time may be perfectly exact and the table still cannot be built. Labelling it requires-exact-birth-time
            // would tell a user to go and fix a birth time that is already correct, in the one place this module is
            // trying hardest to be honest about why something is missing.
            unsupported.Add(new KundaliUnsupportedField(nameof(KundaliAshtakavargaSection.Bhinna),
                KundaliUnsupportedReasons.UnvalidatedReference));
            unsupported.Add(new KundaliUnsupportedField(nameof(KundaliAshtakavargaSection.Sarva),
                KundaliUnsupportedReasons.UnvalidatedReference));

            return new KundaliAshtakavargaSection(ashtakavargaRules.RulesVersion,
                new Dictionary<string, IReadOnlyList<int>>(StringComparer.Ordinal), [],
                new KundaliAshtakavargaTotals(new Dictionary<string, int>(StringComparer.Ordinal), 0),
                unsupported);
        }

        var bhinna = ashtakavargaRules.ScoredPlanets.ToDictionary(
            planet => planet,
            planet => ashtakavargaRules.Bhinna(planet, signByReference),
            StringComparer.Ordinal);

        // Sarva is derived from the bhinnas inside the rules, so the reconciliation the contract demands holds by
        // construction rather than by two implementations agreeing.
        var sarva = ashtakavargaRules.Sarva(bhinna.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray(),
            StringComparer.Ordinal));

        var perPlanet = bhinna.ToDictionary(pair => pair.Key, pair => pair.Value.Sum(), StringComparer.Ordinal);

        // Prastara is optional: a rule set that does not publish contributor rows leaves it out rather than half-filled.
        var prastara = new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<int>>>(StringComparer.Ordinal);
        foreach (var planet in ashtakavargaRules.ScoredPlanets)
        {
            if (ashtakavargaRules.Prastara(planet, signByReference) is { } rows)
                prastara[planet] = rows;
        }

        return new KundaliAshtakavargaSection(
            ashtakavargaRules.RulesVersion,
            bhinna.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<int>)pair.Value, StringComparer.Ordinal),
            sarva,
            new KundaliAshtakavargaTotals(perPlanet, sarva.Sum()),
            unsupported,
            prastara.Count == ashtakavargaRules.ScoredPlanets.Count ? prastara : null,
            ashtakavargaRules.SarvaStrongThreshold);
    }

    /// <summary>
    /// Maps each reference point to its sign index, the ascendant included when the engine published it. A withheld
    /// ascendant is reported with the engine's own reason and leaves the map one short, so no table is scored.
    /// </summary>
    private static Dictionary<string, int> SignByReference(KundaliEngineResult engine,
        List<KundaliUnsupportedField> unsupported)
    {
        var signs = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var graha in engine.GrahaPositions ?? [])
        {
            if (graha.Sign is null || graha.SiderealLongitude is not { } longitude)
                continue;

            signs[graha.Graha] = ((int)Math.Floor(longitude / 30.0) % 12 + 12) % 12;
        }

        // The ascendant is a reference point of every classical table. Its absence is reported with its own reason
        // rather than folded into a generic gap.
        if (engine.SiderealAscendantLongitude is { } ascendant)
            signs[AscendantKey] = SignOfLongitude(ascendant);
        else
            unsupported.Add(new KundaliUnsupportedField(AscendantKey, AscendantReasonOf(engine)));
        return signs;
    }

    private static IReadOnlyList<string> AshtakavargaScored() => AshtakavargaScoredPlanets;

    private static readonly string[] AshtakavargaScoredPlanets =
        ["Sun", "Moon", "Mars", "Mercury", "Jupiter", "Venus", "Saturn"];


    private static KundaliView EmptyView(Guid profileId) => new(
        new KundaliAggregate(Guid.Empty, profileId, null, 0, DateTimeOffset.MinValue, DateTimeOffset.MinValue),
        null);

    /// <summary>
    /// Stamps the revision identity and the current/stale verdict onto a view (KUN-21). The verdict is decided here, from
    /// the profile revision the caller just read, so no consumer has to reconstruct the rule from hashes and statuses.
    /// </summary>
    private static KundaliView Stamped(KundaliView view, Guid accountId, long profileRevision,
        string ashtakavargaRulesVersion, string shadbalaRulesVersion, string yogaRulesVersion)
    {
        var revision = view.CurrentRevision;
        var inputRevision = revision is null ? 0 : view.InputRevision;
        var isCurrent = revision is
        {
            Status: KundaliGenerationStatus.Succeeded,
            SupersededByRevision: null
        } && inputRevision == profileRevision;

        var revisionKey = revision is null || inputRevision == 0
            ? null
            : KundaliCacheKeys.RevisionKey(accountId, view.Aggregate.ProfileId, inputRevision, revision.Provenance,
                RuleSetVersions(revision.Provenance, ashtakavargaRulesVersion, shadbalaRulesVersion, yogaRulesVersion));

        return view with
        {
            ProfileRevision = profileRevision,
            InputRevision = inputRevision,
            IsCurrent = isCurrent,
            RevisionKey = revisionKey
        };
    }

    private static KundaliPreferences DefaultPreferences() => new("North", 0, DateTimeOffset.MinValue);
    /// <summary>
    /// KUN-13: why Sade Sati has nothing to report at the reference instant, when that is a fact about time rather
    /// than a gap in the calculation. Kept here so the UI has one vocabulary for "not yet" and one for "not known".
    /// </summary>
    private static class SadeSatiPhaseNames
    {
        /// <summary>A following interval exists, but every phase of it starts after the reference instant.</summary>
        public const string AfterInterval = "not-yet-active";
    }



    /// <summary>
    /// KUN-16 remedies (api#128). The production emission rule is applied here: a remedy is never written beside a
    /// finding that was not evaluated. The read-time resolver is not applied here - see RemedyEmission's remarks for
    /// why only one of the two may act at this layer.
    /// </summary>
    /// <remarks>
    /// Findings are taken from the current engine result, so the status carried on each emitted remedy is this run's
    /// status. Nothing withheld or unassessed is emitted; each suppressed finding is reported through
    /// <c>Unsupported</c> instead, merged with the capability path's entries so neither producer loses its own.
    /// </remarks>
    public async Task<KundaliRemediesSection> GetRemediesAsync(ClaimsPrincipal user, Guid profileId,
        CancellationToken token)
    {
        var display = await ReadOwnedDisplayAsync(user, profileId, token);
        var metadata = await metadataReader.GetAsync(user, token);

        var engine = calculationEngine.Calculate(new KundaliEngineInput(
            display.BirthDate, display.BirthTimeMode, display.BirthTime, display.Latitude, display.Longitude,
            display.TimezoneId, metadata.Ayanamsa));

        // Capability-path entries: a graha without a published longitude. Kept separate so the merge below has two
        // genuine producers rather than one list pretending to be two.
        var capabilityUnsupported = (engine.GrahaPositions ?? [])
            .Where(position => !position.SiderealLongitude.HasValue)
            .Select(position => new KundaliUnsupportedField(position.Graha,
                KundaliUnsupportedReasons.UnvalidatedReference))
            .ToArray();

        // Every finding the yoga/dosha evaluation knows about, with its state as of this run. A finding absent from the
        // evaluated set but present in the not-evaluated set is NotEvaluated; one in neither is simply not offered.
        var evaluation = yogaRules.Evaluate(BuildSignByGraha(engine), BuildLongitudeByGraha(engine));
        var stateByCode = new Dictionary<string, RemedyFindingState>(StringComparer.Ordinal);
        foreach (var assessed in evaluation.Evaluated)
            stateByCode[assessed.Code] = RemedyFindingState.Evaluated;
        foreach (var missed in evaluation.NotEvaluated)
            stateByCode[missed.Code] = RemedyFindingState.NotEvaluated;

        var candidates = RemedyCatalogue.All
            .Select(remedy => (remedy, state: stateByCode.TryGetValue(remedy.FindingCode, out var state)
                ? state
                : RemedyFindingState.NotEvaluated));

        var (emitted, emissionUnsupported) = RemedyEmission.Select(candidates);

        // Findings and catalogue compared HERE, not in RemedyEmission.Select: that loop iterates the CATALOGUE, so a
        // finding the catalogue has no entry for is never visited and cannot be reported from there. This is the only
        // place where both sets are in hand.
        //
        // Only a positively Evaluated finding can produce CatalogueMissing. A NotEvaluated finding stays NotEvaluated
        // even when the catalogue is also empty: "we did not assess it" is a fact about the engine, "the catalogue has
        // nothing" is only a fact about us, and the engine fact outranks it. Without this filter the new outcome would
        // absorb the old distinction instead of adding to it.
        var catalogueMissing = stateByCode
            .Where(finding => finding.Value == RemedyFindingState.Evaluated
                && RemedyCatalogue.For(finding.Key) is null)
            .Select(finding => new KundaliUnsupportedField(finding.Key,
                Reasons.ToWire(RemedyReason.CatalogueMissing)))
            .ToArray();

        // api#154: the same shape one row down. A finding the engine could NOT assess, whose code the catalogue does
        // not carry, was likewise never visited - invisible in both lists. Its reason is InputMissing, not
        // CatalogueMissing: "we did not assess it" is a fact about the engine and outranks "the catalogue has nothing",
        // which is only a fact about us. The distinction is the whole point of this issue, so it is asserted on the
        // wire text rather than on presence alone.
        var unassessableWithoutEntry = stateByCode
            .Where(finding => finding.Value == RemedyFindingState.NotEvaluated
                && RemedyCatalogue.For(finding.Key) is null)
            .Select(finding => new KundaliUnsupportedField(finding.Key,
                Reasons.ToWire(RemedyReason.InputMissing)))
            .ToArray();

        return new KundaliRemediesSection(
            RemedyCatalogue.Version,
            emitted,
            RemedyEmission.MergeUnsupported(capabilityUnsupported, emissionUnsupported, catalogueMissing,
                unassessableWithoutEntry));
    }

    /// <summary>
    /// Sign index 0..11 per graha, plus the ascendant under <see cref="AscendantKey"/> when the engine published it, for
    /// the rule engine. Anything without a published longitude is omitted, so a rule that needs it reports it missing.
    /// </summary>
    private static Dictionary<string, int> BuildSignByGraha(KundaliEngineResult engine)
    {
        var signByGraha = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var position in engine.GrahaPositions ?? [])
        {
            if (position.SiderealLongitude is not null && position.Sign is not null)
                signByGraha[position.Graha] = SignIndex(position.Sign);
        }

        if (engine.SiderealAscendantLongitude is { } ascendant)
            signByGraha[AscendantKey] = SignOfLongitude(ascendant);

        return signByGraha;
    }

    /// <summary>Published sidereal longitude per graha, for the rules decided by degree. Withheld grahas are omitted under
    /// the same test as <see cref="BuildSignByGraha"/>, so a rule never sees a degree for a graha it has no sign for.</summary>
    private static Dictionary<string, double> BuildLongitudeByGraha(KundaliEngineResult engine) =>
        (engine.GrahaPositions ?? [])
            .Where(position => position.SiderealLongitude is not null && position.Sign is not null)
            .ToDictionary(position => position.Graha, position => position.SiderealLongitude!.Value,
                StringComparer.Ordinal);

    /// <summary>The reference-point name of the ascendant, shared by the yoga and Ashtakavarga rule sets.</summary>
    private const string AscendantKey = "Ascendant";

    /// <summary>The yoga catalogue code of the Manglik dosha.</summary>
    private const string ManglikCode = "manglik";

    /// <summary>Zero-based whole sign (0 = Aries) of a sidereal longitude, wrapping negatives forward.</summary>
    private static int SignOfLongitude(double longitude) => ((int)Math.Floor(longitude / 30.0) % 12 + 12) % 12;

    /// <summary>Whole-sign house 1..12 of a sign counted from the ascendant's sign, the ascendant's sign being the 1st.</summary>
    private static int WholeSignHouse(int sign, int ascendantSign) => ((sign - ascendantSign + 12) % 12) + 1;

    /// <summary>The published ascendant: sign, arc within it, and nakshatra, all from the sidereal longitude.</summary>
    private static KundaliAscendant AscendantOf(double longitude)
    {
        var sign = SignOfLongitude(longitude);
        return new KundaliAscendant(KundaliSigns.NameOf(sign), NatalGrahaPlacements.DegreeWithinSign(longitude),
            NakshatraNames[(int)Math.Floor(longitude / NakshatraSpan) % 27]);
    }

    /// <summary>Why the engine did not publish the ascendant: its own gap reason, or unvalidated when it gave none.</summary>
    private static string AscendantReasonOf(KundaliEngineResult engine) =>
        engine.Gaps.FirstOrDefault(gap => gap.Path == AscendantKey)?.Reason
        ?? KundaliUnsupportedReasons.UnvalidatedReference;

}
