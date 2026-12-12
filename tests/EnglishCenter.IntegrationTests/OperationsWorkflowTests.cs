using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using EnglishCenter.Modules.Enrollment.Application.Monitoring;
using EnglishCenter.Modules.Enrollment.Application.Registrations;
using EnglishCenter.Modules.Finance.Application.Invoices;
using EnglishCenter.Modules.Identity.Application.Authentication;
using Xunit;

namespace EnglishCenter.IntegrationTests;

public sealed partial class Tv3Week3Tests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Operations_TransferReconciliationTracesOriginalInvoiceAcrossMultipleTransfers(bool paid)
    {
        var nextClass = await CreateClass(tuition: 5_000_000);
        var finalClass = await CreateClass(tuition: 3_000_000);
        using var enrolled = await Enroll();
        enrolled.EnsureSuccessStatusCode();
        var original = (await enrolled.Content.ReadFromJsonAsync<EnrollmentResponse>())!;
        var invoice = await GetInvoice(original.Id);
        if (paid)
        {
            using var payment = await _client.PostAsync($"/api/finance/invoices/{invoice.Id}/pay", null);
            payment.EnsureSuccessStatusCode();
            invoice = await GetInvoice(original.Id);
        }

        var before = await _client.GetFromJsonAsync<TransferReconciliationResponse>(
            $"{Url}/{original.Id}/transfer-reconciliation");
        Assert.Equal(new(original.StudentId, original.Id, 4_500_000), before);
        using var firstMove = await Move(original.Id, nextClass);
        firstMove.EnsureSuccessStatusCode();
        var first = (await firstMove.Content.ReadFromJsonAsync<EnrollmentResponse>())!;
        using var secondMove = await Move(first.Id, finalClass);
        secondMove.EnsureSuccessStatusCode();
        var final = (await secondMove.Content.ReadFromJsonAsync<EnrollmentResponse>())!;
        var path = $"{Url}/{final.Id}/transfer-reconciliation";
        using var response = await _client.GetAsync(path);
        response.EnsureSuccessStatusCode();
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal(new TransferReconciliationResponse(original.StudentId, original.Id, 3_000_000m),
            await response.Content.ReadFromJsonAsync<TransferReconciliationResponse>());
        Assert.Equal(invoice, await GetInvoice(original.Id));
        Assert.Single(_factory.Invoices);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"{Url}/{Guid.NewGuid()}/transfer-reconciliation")).StatusCode);

        await Login("Teacher");
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync(path)).StatusCode);
        await Login("Student");
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync(path)).StatusCode);
        _client.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task Operations_StudentEnrollmentHistoryIsPagedScopedAndRestrictedToManagers()
    {
        using var enrolled = await Enroll();
        using var unrelated = await Enroll(_other);
        enrolled.EnsureSuccessStatusCode();
        unrelated.EnsureSuccessStatusCode();
        var initial = (await enrolled.Content.ReadFromJsonAsync<EnrollmentResponse>())!;
        var destination = await CreateClass();
        using var move = await Move(initial.Id, destination);
        move.EnsureSuccessStatusCode();
        var path = $"{Url}/by-student/{_student}?pageSize=1";

        foreach (var role in new[] { "Staff", "Admin" })
        {
            await Login(role);
            var first = (await _client.GetFromJsonAsync<PageResult<MyEnrollmentResponse>>(path))!;
            var second = (await _client.GetFromJsonAsync<PageResult<MyEnrollmentResponse>>($"{path}&page=2"))!;
            Assert.Equal(2, first.Total);
            Assert.Equal(2, second.Total);
            var history = first.Items.Concat(second.Items).ToArray();
            Assert.Contains(history, row => row.Id == initial.Id && row.Status == "Cancelled");
            Assert.Contains(history, row => row.ClassId == destination && row.Status == "Active");
        }
        await Login("Student");
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync(path)).StatusCode);
        await Login("Teacher");
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task Operations_InvoiceReportFiltersBeforePagingAndExportsMatchingRowsOnly()
    {
        const string invoices = "/api/finance/invoices";
        using var student = await _client.PostAsJsonAsync("/api/identity/users",
            new CreateUserRequest("csv-formula@week3.test", "=1+1, \"CSV\"", Password, "Student"));
        student.EnsureSuccessStatusCode();
        var csvStudent = (await student.Content.ReadFromJsonAsync<UserResponse>())!.Id;
        var additionalClass = await CreateClass(tuition: 3_000_000);
        using var first = await Enroll();
        using var second = await Enroll(csvStudent);
        using var third = await _client.PostAsJsonAsync(Url, Request(_student) with { ClassId = additionalClass });
        using var unrelated = await _client.PostAsJsonAsync(Url, Request(_other) with { ClassId = additionalClass });
        foreach (var response in new[] { first, second, third, unrelated }) response.EnsureSuccessStatusCode();
        var firstInvoice = await GetInvoice((await first.Content.ReadFromJsonAsync<EnrollmentResponse>())!.Id);
        var secondInvoice = await GetInvoice((await second.Content.ReadFromJsonAsync<EnrollmentResponse>())!.Id);
        var unpaid = await GetInvoice((await third.Content.ReadFromJsonAsync<EnrollmentResponse>())!.Id);

        var localNow = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7));
        var nextMonth = new DateTimeOffset(localNow.Year, localNow.Month, 1, 0, 0, 0, localNow.Offset).AddMonths(1);
        _factory.Clock.UtcNow = nextMonth.AddSeconds(-1);
        (await _client.PostAsync($"{invoices}/{firstInvoice.Id}/pay", null)).EnsureSuccessStatusCode();
        _factory.Clock.UtcNow = nextMonth;
        (await _client.PostAsync($"{invoices}/{secondInvoice.Id}/pay", null)).EnsureSuccessStatusCode();
        var month = nextMonth.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var paidFilter = $"status=Paid&month={month}&dateBasis=Paid&classId={_class}";
        var page = (await _client.GetFromJsonAsync<InvoicePage>($"{invoices}?{paidFilter}&pageSize=1"))!;
        var listed = Assert.Single(page.Items);
        Assert.Equal(secondInvoice.Id, listed.Id);
        Assert.Equal("=1+1, \"CSV\"", listed.StudentName);
        var totals = (await _client.GetFromJsonAsync<InvoiceReportTotals>($"{invoices}/summary?{paidFilter}"))!;
        Assert.Equal(new(1, secondInvoice.Amount, secondInvoice.Amount, 0, 0), totals);

        using var exported = await _client.GetAsync($"{invoices}/export?{paidFilter}");
        exported.EnsureSuccessStatusCode();
        Assert.Equal("text/csv", exported.Content.Headers.ContentType?.MediaType);
        Assert.True(exported.Headers.CacheControl?.NoStore);
        var bytes = await exported.Content.ReadAsByteArrayAsync();
        Assert.True(bytes.AsSpan().StartsWith(new UTF8Encoding(true).GetPreamble()));
        var report = Encoding.UTF8.GetString(bytes);
        Assert.Contains(secondInvoice.InvoiceNo, report);
        Assert.Contains("\"'=1+1, \"\"CSV\"\"\"", report);
        Assert.DoesNotContain(firstInvoice.InvoiceNo, report);
        Assert.DoesNotContain(unpaid.InvoiceNo, report);

        var vietnam = TimeSpan.FromHours(7);
        var dueDate = new DateTimeOffset(unpaid.DueDate.ToDateTime(TimeOnly.MinValue), vietnam);
        var overdueFilter = $"status=Overdue&studentId={_student}";
        _factory.Clock.UtcNow = dueDate;
        Assert.Empty((await _client.GetFromJsonAsync<InvoicePage>($"{invoices}?{overdueFilter}"))!.Items);
        var overdueAt = dueDate.AddDays(1);
        _factory.Clock.UtcNow = overdueAt;
        Assert.Equal(unpaid.Id, Assert.Single((await _client.GetFromJsonAsync<InvoicePage>($"{invoices}?{overdueFilter}"))!.Items).Id);

        // The as-of summary only counts a payment after it has happened.
        _factory.Clock.UtcNow = overdueAt > nextMonth ? overdueAt : nextMonth;
        var studentDebt = (await _client.GetFromJsonAsync<FinanceDashboardSummary>($"{invoices}/tuition-summary?studentId={_student}"))!;
        Assert.Equal(unpaid.Amount, studentDebt.Tuition.Outstanding);
        Assert.Equal(unpaid.Amount, studentDebt.Tuition.Overdue);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync($"{invoices}/summary?month=2026-13")).StatusCode);

        _factory.Clock.UtcNow = null;
        await Login("Student");
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync($"{invoices}/export?{paidFilter}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync($"{invoices}/summary?{paidFilter}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync($"{invoices}/tuition-summary?studentId={_student}")).StatusCode);
        var ownInvoices = (await _client.GetFromJsonAsync<InvoicePage>($"{invoices}?studentId={csvStudent}&status=Unpaid"))!;
        Assert.Equal(unpaid.Id, Assert.Single(ownInvoices.Items).Id);
    }
}
