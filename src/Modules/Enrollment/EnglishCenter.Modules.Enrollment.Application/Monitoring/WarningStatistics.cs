using EnglishCenter.Modules.Academic.Contracts.Statistics;

namespace EnglishCenter.Modules.Enrollment.Application.Monitoring;

public interface IWarningStatisticsStore
{
    Task<int> CountWarningsAsync(Guid studentId, DateTime from, DateTime to, DateTime asOf, CancellationToken ct);
}

internal sealed class WarningStatistics(IWarningStatisticsStore store) : IPersonalStatsContributor
{
    public string Key => "warnings";

    public async Task<StatsContribution> ReadAsync(StatsPeriod period, CancellationToken ct)
    {
        var asOf = period.AsOfUtc.UtcDateTime;
        var current = await store.CountWarningsAsync(period.StudentId, period.CurrentFromUtc.UtcDateTime, period.CurrentToUtc.UtcDateTime, asOf, ct);
        var previous = await store.CountWarningsAsync(period.StudentId, period.PreviousFromUtc.UtcDateTime, period.PreviousToUtc.UtcDateTime, asOf, ct);
        // Warnings record issuance only; there is no expiry or resolution state.
        return new([new("issuedCount", current, previous), new("activeCount", null, null)]);
    }
}
