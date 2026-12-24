using Microsoft.Extensions.Logging;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.VedicProfiles.Shared;

namespace MyVedicStar.Kundali.Business;

/// <summary>
/// Decides where each yoga verdict comes from: asks the Rule Engine for the chart and merges its answer over Star's own
/// verdicts. If the engine gives no answer, Star's verdicts are returned unchanged (the port has already logged why),
/// so the yogas section never fails because of the engine.
/// </summary>
internal sealed partial class KundaliYogaSourcing(IKundaliRuleEngine ruleEngine, IKundaliDignityRules dignity,
    KundaliEngineVersions versions, ILogger<KundaliYogaSourcing> logger)
{
    public async Task<(IReadOnlyList<KundaliYogaAssessment> Evaluated, IReadOnlyList<KundaliYogaAssessment> NotEvaluated,
        string? Release)> ResolveAsync(IReadOnlyList<KundaliYogaAssessment> starEvaluated,
        IReadOnlyList<KundaliYogaAssessment> starNotEvaluated, KundaliEngineResult engine,
        KundaliAstronomyMetadata metadata, BirthTimeMode birthTimeMode, CancellationToken token)
    {
        var outcome = await EvaluateAsync(engine, metadata, birthTimeMode, token);
        var (evaluated, notEvaluated) = KundaliYogaSourceMerger.Merge(starEvaluated, starNotEvaluated, outcome);
        return (evaluated, notEvaluated, outcome.IsAvailable ? outcome.Release : null);
    }

    /// <summary>The port promises not to throw; this guard keeps that promise for the page even if an adapter breaks
    /// it, so a defect in the engine path can never take the yogas section down.</summary>
    private async Task<KundaliRuleEngineOutcome> EvaluateAsync(KundaliEngineResult engine,
        KundaliAstronomyMetadata metadata, BirthTimeMode birthTimeMode, CancellationToken token)
    {
        try
        {
            var chart = KundaliRuleEngineChartBuilder.Build(engine, metadata, birthTimeMode, versions.Engine, dignity);
            return await ruleEngine.EvaluateNatalAsync(chart, token);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !token.IsCancellationRequested)
        {
            LogFallback(logger, exception);
            return KundaliRuleEngineOutcome.Unavailable(KundaliRuleEngineUnavailableReasons.Unreachable);
        }
    }

    [LoggerMessage(EventId = 7310, Level = LogLevel.Error,
        Message = "Rule engine path failed unexpectedly; Kundali yogas fall back to Star's own rules")]
    private static partial void LogFallback(ILogger logger, Exception exception);
}

/// <summary>The default port: no engine on this host, so every yoga is Star's own. Logs nothing.</summary>
internal sealed class UnconfiguredRuleEngine : IKundaliRuleEngine
{
    public Task<KundaliRuleEngineOutcome> EvaluateNatalAsync(KundaliRuleEngineChart chart, CancellationToken token) =>
        Task.FromResult(KundaliRuleEngineOutcome.Unavailable(KundaliRuleEngineUnavailableReasons.NotConfigured));
}
