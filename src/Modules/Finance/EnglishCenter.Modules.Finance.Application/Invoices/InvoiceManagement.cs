using System.Globalization;
using EnglishCenter.BuildingBlocks.EventBus;
using EnglishCenter.Modules.Finance.Contracts.IntegrationEvents;
using EnglishCenter.Modules.Finance.Domain.Invoices;
using EnglishCenter.Modules.Identity.Contracts;

namespace EnglishCenter.Modules.Finance.Application.Invoices;

public sealed record InvoicePage(IReadOnlyList<InvoiceResponse> Items, int Total, int Page, int PageSize);
public sealed record TuitionTotals(decimal Collected, decimal Outstanding, decimal Overdue);
public sealed record FinanceDashboardSummary(string Month, DateOnly AsOfDate, TuitionTotals Tuition);

// Raw (unvalidated) report filters from the API layer. Status: Paid|Unpaid|Overdue (Unpaid includes Overdue).
// Month: yyyy-MM in Vietnam time; DateBasis: Issued (default) or Paid decides which timestamp Month applies to.
public sealed record InvoiceCriteria(Guid? StudentId, Guid? ClassId, string? Status, string? Month, string? DateBasis);
// Validated filter; the month is already converted to a half-open UTC range [FromUtc, ToUtc).
public sealed record InvoiceFilter(Guid? StudentId, Guid? ClassId, string? Status, string DateBasis, DateTime? FromUtc, DateTime? ToUtc);
public sealed record InvoiceReportTotals(int Count, decimal Amount, decimal Collected, decimal Outstanding, decimal Overdue);
public sealed record InvoiceExport(string FileName, Func<TextWriter, CancellationToken, Task> WriteAsync);

public interface IInvoiceManagementStore
{
    Task<Invoice?> FindAsync(Guid id, CancellationToken ct);
    Task<InvoicePage> ListAsync(InvoiceFilter filter, int page, int size, DateOnly today, CancellationToken ct);
    Task<InvoiceReportTotals> SummarizeAsync(InvoiceFilter filter, DateOnly today, CancellationToken ct);
    Task<IReadOnlyList<Invoice>> ReadExportAsync(InvoiceFilter filter, DateOnly today, int limit, CancellationToken ct);
    Task<TuitionTotals> SummarizeTuitionAsync(Guid? studentId, DateTime monthStartUtc, DateTime asOfUtc, DateOnly today, CancellationToken ct);
    Task<Invoice> MarkPaidAsync(Guid id, Guid confirmedBy, DateTime paidAt, CancellationToken ct);
}

public sealed class InvoiceManagement(IInvoiceManagementStore store, InvoiceQuery query, IEventBus events, TimeProvider clock,
    IUserDisplayDirectory users)
{
    public async Task<InvoiceResponse> GetAsync(Guid id, CancellationToken ct)
    {
        var student = await query.StudentFilterAsync(null, ct);
        var x = await store.FindAsync(id, ct);
        if (x is null || (student.HasValue && student != x.StudentId)) throw new FinanceFailure(404, "Invoice not found.");
        return InvoiceQuery.Response(x, query.TodayInVietnam);
    }
    public Task<InvoicePage> ListAsync(Guid? filter, int page, int size, CancellationToken ct) =>
        ListAsync(new InvoiceCriteria(filter, null, null, null, null), page, size, ct);

    public async Task<InvoicePage> ListAsync(InvoiceCriteria criteria, int page, int size, CancellationToken ct)
    {
        var student = await query.StudentFilterAsync(criteria.StudentId, ct);
        if (page < 1 || page > 1_000_000 || size < 1) throw new FinanceFailure(400, "Invalid pagination.");
        var filter = ParseFilter(criteria with { StudentId = student });
        var result = await store.ListAsync(filter, page, Math.Min(size, 100), query.TodayInVietnam, ct);
        if (!query.IsManager || result.Items.Count == 0) return result;
        var names = await users.FindNamesAsync(result.Items.Select(x => x.StudentId).Distinct().ToArray(), ct);
        return result with { Items = result.Items.Select(x => x with { StudentName = names.GetValueOrDefault(x.StudentId) }).ToArray() };
    }

    // Totals come from the database for every matching row, never from the current page.
    public async Task<InvoiceReportTotals> SummarizeAsync(InvoiceCriteria criteria, CancellationToken ct)
    {
        await query.EnsureManagerAsync(ct);
        return await store.SummarizeAsync(ParseFilter(criteria), query.TodayInVietnam, ct);
    }

    public const int MaxExportRows = 50_000;

    // Authorization, validation and the size check run before any byte is written, so errors still become HTTP errors.
    public async Task<InvoiceExport> PrepareExportAsync(InvoiceCriteria criteria, CancellationToken ct)
    {
        await query.EnsureManagerAsync(ct);
        var filter = ParseFilter(criteria);
        var today = query.TodayInVietnam;
        // Read at most one extra row in the same snapshot; a count-then-read can silently truncate concurrent updates.
        var rows = await store.ReadExportAsync(filter, today, MaxExportRows + 1, ct);
        if (rows.Count > MaxExportRows)
            throw new FinanceFailure(422, $"Export is limited to {MaxExportRows} invoices. Narrow the filters.");
        var names = await users.FindNamesAsync(rows.Select(x => x.StudentId).Distinct().ToArray(), ct);
        var name = $"invoices-{clock.GetUtcNow().ToOffset(TimeSpan.FromHours(7)):yyyyMMdd-HHmm}.csv";
        return new(name, (writer, token) => InvoiceCsv.WriteAsync(writer, rows, names, today, token));
    }

    private static InvoiceFilter ParseFilter(InvoiceCriteria c)
    {
        var status = string.IsNullOrWhiteSpace(c.Status) ? null : c.Status.Trim() switch
        {
            var s when s.Equals("Paid", StringComparison.OrdinalIgnoreCase) => "Paid",
            var s when s.Equals("Unpaid", StringComparison.OrdinalIgnoreCase) => "Unpaid",
            var s when s.Equals("Overdue", StringComparison.OrdinalIgnoreCase) => "Overdue",
            _ => throw new FinanceFailure(400, "Invalid invoice status."),
        };
        var basis = string.IsNullOrWhiteSpace(c.DateBasis) ? "Issued" : c.DateBasis.Trim() switch
        {
            var s when s.Equals("Issued", StringComparison.OrdinalIgnoreCase) => "Issued",
            var s when s.Equals("Paid", StringComparison.OrdinalIgnoreCase) => "Paid",
            _ => throw new FinanceFailure(400, "Invalid date basis."),
        };
        DateTime? from = null, to = null;
        if (!string.IsNullOrWhiteSpace(c.Month))
        {
            if (!DateTime.TryParseExact(c.Month.Trim(), "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var month) || month.Year is < 2000 or > 2100)
                throw new FinanceFailure(400, "Invalid month.");
            // Vietnam calendar month expressed as a half-open UTC range.
            from = DateTime.SpecifyKind(month.AddHours(-7), DateTimeKind.Utc);
            to = DateTime.SpecifyKind(month.AddMonths(1).AddHours(-7), DateTimeKind.Utc);
        }
        return new(c.StudentId, c.ClassId, status, basis, from, to);
    }

    public async Task<FinanceDashboardSummary> GetDashboardSummaryAsync(CancellationToken ct)
    {
        await query.EnsureAdminAsync(ct);
        return await SummarizeTuitionAsync(null, ct);
    }

    // Same single-statement cutoff logic as the dashboard, scoped to one student in the database.
    public async Task<FinanceDashboardSummary> GetStudentTuitionSummaryAsync(Guid studentId, CancellationToken ct)
    {
        await query.EnsureManagerAsync(ct);
        if (studentId == Guid.Empty) throw new FinanceFailure(400, "Student id is required.");
        return await SummarizeTuitionAsync(studentId, ct);
    }

    private async Task<FinanceDashboardSummary> SummarizeTuitionAsync(Guid? studentId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var vietnamNow = now.ToOffset(TimeSpan.FromHours(7));
        var today = DateOnly.FromDateTime(vietnamNow.DateTime);
        var monthStart = new DateTimeOffset(vietnamNow.Year, vietnamNow.Month, 1, 0, 0, 0, vietnamNow.Offset);
        var totals = await store.SummarizeTuitionAsync(studentId, monthStart.UtcDateTime, now.UtcDateTime, today, ct);
        return new(monthStart.ToString("yyyy-MM", CultureInfo.InvariantCulture), today, totals);
    }

    public async Task<InvoiceResponse> MarkPaidAsync(Guid id, CancellationToken ct)
    {
        var actor = await query.EnsureManagerAsync(ct);
        var utc = clock.GetUtcNow().UtcDateTime;
        var value = await store.MarkPaidAsync(id, actor, new(utc.Ticks / 10 * 10, DateTimeKind.Utc), ct);
        await PublishAsync(value, ct);
        return InvoiceQuery.Response(value, query.TodayInVietnam);
    }
    public async Task ReplayPaymentAsync(Guid id, CancellationToken ct)
    {
        await query.EnsureManagerAsync(ct);
        var value = await store.FindAsync(id, ct) ?? throw new FinanceFailure(404, "Invoice not found.");
        if (value.Status != "Paid") throw new FinanceFailure(409, "Invoice has not been paid.");
        await PublishAsync(value, ct);
    }
    private Task PublishAsync(Invoice x, CancellationToken ct) => events.PublishAsync(
        new InvoicePaidIntegrationEvent(x.Id, x.EnrollmentId, x.StudentId, x.PaidAt!.Value)
        { EventId = x.Id, OccurredOnUtc = x.PaidAt.Value }, ct);
}
