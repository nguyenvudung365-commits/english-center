using EnglishCenter.Modules.Finance.Application.Abstractions;
using EnglishCenter.Modules.Finance.Domain.Invoices;
using Microsoft.EntityFrameworkCore;
using EnglishCenter.Modules.Finance.Application.Invoices;

namespace EnglishCenter.Modules.Finance.Infrastructure.Persistence;

internal sealed class InvoiceStore(FinanceDbContext db) : IInvoiceStore, IInvoiceManagementStore
{
    public Task<Invoice?> FindAsync(Guid id, CancellationToken ct) => db.Invoices.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);

    // One predicate shared by list, totals, count and export so they can never disagree.
    private IQueryable<Invoice> Filtered(InvoiceFilter f, DateOnly today)
    {
        var query = db.Invoices.AsNoTracking();
        if (f.StudentId is { } student) query = query.Where(x => x.StudentId == student);
        if (f.ClassId is { } classId) query = query.Where(x => x.ClassId == classId);
        query = f.Status switch
        {
            "Paid" => query.Where(x => x.Status == "Paid"),
            "Unpaid" => query.Where(x => x.Status == "Unpaid"),
            "Overdue" => query.Where(x => x.Status == "Unpaid" && x.DueDate < today),
            _ => query,
        };
        if (f.FromUtc is { } from && f.ToUtc is { } to)
            query = f.DateBasis == "Paid"
                ? query.Where(x => x.PaidAt >= from && x.PaidAt < to)
                : query.Where(x => x.IssuedAt >= from && x.IssuedAt < to);
        return query;
    }

    public async Task<InvoicePage> ListAsync(InvoiceFilter filter, int page, int size, DateOnly today, CancellationToken ct)
    {
        var query = Filtered(filter, today);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.IssuedAt).ThenBy(x => x.Id).Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return new(items.Select(x => InvoiceQuery.Response(x, today)).ToList(), total, page, size);
    }

    public async Task<IReadOnlyList<Invoice>> ReadExportAsync(InvoiceFilter filter, DateOnly today, int limit, CancellationToken ct) =>
        await Filtered(filter, today).OrderByDescending(x => x.IssuedAt).ThenBy(x => x.Id).Take(limit).ToListAsync(ct);

    public async Task<InvoiceReportTotals> SummarizeAsync(InvoiceFilter filter, DateOnly today, CancellationToken ct) =>
        await Filtered(filter, today).GroupBy(_ => 1).Select(rows => new InvoiceReportTotals(
                rows.Count(),
                rows.Sum(x => x.Amount),
                rows.Sum(x => x.Status == "Paid" ? x.Amount : 0m),
                rows.Sum(x => x.Status == "Unpaid" ? x.Amount : 0m),
                rows.Sum(x => x.Status == "Unpaid" && x.DueDate < today ? x.Amount : 0m)))
            .SingleOrDefaultAsync(ct) ?? new InvoiceReportTotals(0, 0m, 0m, 0m, 0m);

    public async Task<TuitionTotals> SummarizeTuitionAsync(Guid? studentId, DateTime monthStartUtc, DateTime asOfUtc, DateOnly today,
        CancellationToken ct) =>
        await db.Invoices.Where(x => (studentId == null || x.StudentId == studentId) && x.IssuedAt <= asOfUtc &&
                (x.Status == "Unpaid" || (x.Status == "Paid" && x.PaidAt >= monthStartUtc)))
            // A payment that committed after the reporting cutoff was still outstanding at that cutoff.
            .Select(x => new { x.Amount, x.DueDate, Outstanding = x.Status == "Unpaid" || x.PaidAt > asOfUtc })
            .GroupBy(_ => 1)
            .Select(rows => new TuitionTotals(
                rows.Sum(x => !x.Outstanding ? x.Amount : 0m),
                rows.Sum(x => x.Outstanding ? x.Amount : 0m),
                rows.Sum(x => x.Outstanding && x.DueDate < today ? x.Amount : 0m)))
            .SingleOrDefaultAsync(ct) ?? new TuitionTotals(0m, 0m, 0m);

    public async Task<Invoice> MarkPaidAsync(Guid id, Guid confirmedBy, DateTime paidAt, CancellationToken ct)
    {
        var changed = await db.Invoices.Where(x => x.Id == id && x.Status == "Unpaid")
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "Paid").SetProperty(x => x.PaidAt, paidAt)
                .SetProperty(x => x.ConfirmedBy, confirmedBy), ct);
        var value = await FindAsync(id, ct) ?? throw new FinanceFailure(404, "Invoice not found.");
        if (changed == 0) throw new FinanceFailure(409, "Invoice is already paid.");
        return value;
    }

    public Task<Invoice?> FindByEnrollmentAsync(Guid enrollmentId, CancellationToken ct) =>
        db.Invoices.AsNoTracking().SingleOrDefaultAsync(x => x.EnrollmentId == enrollmentId, ct);

    public async Task<Invoice> CreateOnceAsync(Invoice invoice, CancellationToken ct)
    {
        var existing = await FindByEnrollmentAsync(invoice.EnrollmentId, ct);
        if (existing is not null) return Check(existing, invoice);
        db.Invoices.Add(invoice);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            existing = await FindByEnrollmentAsync(invoice.EnrollmentId, ct);
            if (existing is null) throw;
            return Check(existing, invoice);
        }
        return invoice;
    }

    private static Invoice Check(Invoice existing, Invoice candidate)
    {
        if (existing.StudentId != candidate.StudentId || existing.ClassId != candidate.ClassId ||
            existing.Amount != candidate.Amount || existing.DueDate != candidate.DueDate)
            throw new InvalidOperationException($"Conflicting StudentEnrolled for {candidate.EnrollmentId}.");
        return existing;
    }
}
