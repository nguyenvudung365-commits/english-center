using EnglishCenter.Modules.Academic.Contracts.Statistics;

namespace EnglishCenter.Modules.MediaNotification.Application.Feedback;

public interface IFeedbackStatisticsStore
{
    Task<int> CountFeedbackAsync(Guid studentId, DateTime from, DateTime to, DateTime asOf, CancellationToken ct);
}

internal sealed class FeedbackStatistics(IFeedbackStatisticsStore store) : IPersonalStatsContributor
{
    public string Key => "feedback";

    public async Task<StatsContribution> ReadAsync(StatsPeriod period, CancellationToken ct)
    {
        var asOf = period.AsOfUtc.UtcDateTime;
        var current = await store.CountFeedbackAsync(period.StudentId, period.CurrentFromUtc.UtcDateTime, period.CurrentToUtc.UtcDateTime, asOf, ct);
        var previous = await store.CountFeedbackAsync(period.StudentId, period.PreviousFromUtc.UtcDateTime, period.PreviousToUtc.UtcDateTime, asOf, ct);
        return new([new("submittedCount", current, previous)]);
    }
}
