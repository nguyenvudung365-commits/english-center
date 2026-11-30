using EnglishCenter.Modules.Academic.Contracts.Statistics;

namespace EnglishCenter.Modules.Academic.Application.Statistics;

public interface IAssessmentStatisticsStore
{
    Task<IReadOnlyList<AssessmentScore>> ReadAsync(Guid studentId, DateTimeOffset from, DateTimeOffset to,
        DateTimeOffset asOf, CancellationToken ct);
}

public sealed record AssessmentScore(DateTimeOffset GradedAt, decimal Score);

internal sealed class AssessmentStatistics(IAssessmentStatisticsStore store) : IPersonalStatsContributor
{
    public string Key => "assessment";

    public async Task<StatsContribution> ReadAsync(StatsPeriod period, CancellationToken ct)
    {
        var scores = await store.ReadAsync(period.StudentId, period.PreviousFromUtc, period.CurrentToUtc, period.AsOfUtc, ct);
        var current = scores.Where(x => x.GradedAt >= period.CurrentFromUtc).ToArray();
        var previous = scores.Where(x => x.GradedAt < period.PreviousToUtc).ToArray();
        return new([
            new("gradedSubmissionCount", current.Length, previous.Length),
            new("averageGrade", Average(current), Average(previous))
        ]);
    }

    private static decimal? Average(AssessmentScore[] scores) =>
        scores.Length == 0 ? null : Math.Round(scores.Average(x => x.Score), 2, MidpointRounding.AwayFromZero);
}
