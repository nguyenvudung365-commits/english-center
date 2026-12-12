using EnglishCenter.Modules.Academic.Application.Statistics;
using Microsoft.EntityFrameworkCore;

namespace EnglishCenter.Modules.Academic.Infrastructure.Persistence;

internal sealed class AssessmentStatisticsStore(AcademicDbContext db) : IAssessmentStatisticsStore
{
    public async Task<IReadOnlyList<AssessmentScore>> ReadAsync(Guid studentId, DateTimeOffset from, DateTimeOffset to,
        DateTimeOffset asOf, CancellationToken ct)
    {
        var query = db.Submissions.AsNoTracking()
            .Where(x => x.StudentId == studentId && x.GradedAt != null && x.Score != null);
        var filterInDatabase = db.Database.IsNpgsql();
        if (filterInDatabase)
            query = query.Where(x => x.GradedAt >= from && x.GradedAt < to && x.GradedAt <= asOf);
        var scores = await query.Select(x => new AssessmentScore(x.GradedAt!.Value, x.Score!.Value)).ToListAsync(ct);
        // SQLite does not translate DateTimeOffset range comparisons.
        return filterInDatabase ? scores : scores.Where(x => x.GradedAt >= from && x.GradedAt < to && x.GradedAt <= asOf).ToArray();
    }
}
