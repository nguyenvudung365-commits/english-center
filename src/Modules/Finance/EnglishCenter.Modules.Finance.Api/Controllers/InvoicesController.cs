using EnglishCenter.BuildingBlocks.Security;
using EnglishCenter.Modules.Finance.Application.Invoices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace EnglishCenter.Modules.Finance.Api.Controllers;

[ApiController, Route("api/finance/invoices"), Authorize(Roles = Roles.Staff + "," + Roles.Admin + "," + Roles.Student), FinanceErrors]
public sealed class InvoicesController(InvoiceQuery query, InvoiceManagement management) : ControllerBase
{
    private const string Managers = Roles.Staff + "," + Roles.Admin;

    [HttpGet]
    public Task<InvoicePage> List([FromQuery] InvoiceListRequest request, CancellationToken ct) =>
        management.ListAsync(request.ToCriteria(), request.Page, request.PageSize, ct);

    [HttpGet("summary"), Authorize(Roles = Managers)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public Task<InvoiceReportTotals> Summary([FromQuery] InvoiceListRequest request, CancellationToken ct) =>
        management.SummarizeAsync(request.ToCriteria(), ct);

    [HttpGet("export"), Authorize(Roles = Managers)]
    public async Task Export([FromQuery] InvoiceListRequest request, CancellationToken ct)
    {
        var export = await management.PrepareExportAsync(request.ToCriteria(), ct);
        Response.ContentType = "text/csv; charset=utf-8";
        Response.Headers.ContentDisposition = $"attachment; filename=\"{export.FileName}\"";
        Response.Headers.CacheControl = "no-store";
        await using var writer = new StreamWriter(Response.Body, new System.Text.UTF8Encoding(true), leaveOpen: true);
        writer.NewLine = "\r\n";
        await export.WriteAsync(writer, ct);
    }

    [HttpGet("{id:guid}")]
    public Task<InvoiceResponse> GetById(Guid id, CancellationToken ct) => management.GetAsync(id, ct);

    [HttpGet("dashboard-summary"), Authorize(Roles = Roles.Admin)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public Task<FinanceDashboardSummary> GetDashboardSummary(CancellationToken ct) =>
        management.GetDashboardSummaryAsync(ct);

    [HttpGet("tuition-summary"), Authorize(Roles = Managers)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public Task<FinanceDashboardSummary> GetStudentTuitionSummary([FromQuery] Guid studentId, CancellationToken ct) =>
        management.GetStudentTuitionSummaryAsync(studentId, ct);

    [HttpPost("{id:guid}/pay"), Authorize(Roles = Managers)]
    public Task<InvoiceResponse> Pay(Guid id, CancellationToken ct) => management.MarkPaidAsync(id, ct);

    [HttpPost("{id:guid}/payment/replay"), Authorize(Roles = Managers)]
    public async Task<IActionResult> ReplayPayment(Guid id, CancellationToken ct)
    { await management.ReplayPaymentAsync(id, ct); return Accepted(); }

    [HttpGet("by-enrollment/{enrollmentId:guid}")]
    public async Task<ActionResult<InvoiceResponse>> Get(Guid enrollmentId, CancellationToken ct)
    {
        var value = await query.GetAsync(enrollmentId, ct);
        return value is null ? NotFound() : Ok(value);
    }
}

// Query-string contract of GET /api/finance/invoices[/summary|/export]; mapped to the application filter explicitly.
public sealed class InvoiceListRequest
{
    public Guid? StudentId { get; init; }
    public Guid? ClassId { get; init; }
    public string? Status { get; init; }
    public string? Month { get; init; }
    public string? DateBasis { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 20;

    internal InvoiceCriteria ToCriteria() => new(StudentId, ClassId, Status, Month, DateBasis);
}

public sealed class FinanceErrorsAttribute : ExceptionFilterAttribute
{
    public override void OnException(ExceptionContext context)
    {
        if (context.Exception is not FinanceFailure failure) return;
        context.Result = new ObjectResult(new ProblemDetails { Status = failure.Status, Title = failure.Message })
            { StatusCode = failure.Status };
        context.ExceptionHandled = true;
    }
}
