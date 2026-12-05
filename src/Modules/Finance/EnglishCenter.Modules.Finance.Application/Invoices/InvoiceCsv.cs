using System.Globalization;
using EnglishCenter.Modules.Finance.Domain.Invoices;

namespace EnglishCenter.Modules.Finance.Application.Invoices;

internal static class InvoiceCsv
{
    private static readonly TimeSpan Vietnam = TimeSpan.FromHours(7);

    public static async Task WriteAsync(TextWriter writer, IReadOnlyList<Invoice> rows,
        IReadOnlyDictionary<Guid, string> names, DateOnly today, CancellationToken ct)
    {
        await writer.WriteLineAsync("Số hóa đơn,ID học viên,Họ và tên,ID lớp,Số tiền (VND),Trạng thái,Phát hành (UTC+7),Hạn thanh toán,Thanh toán lúc (UTC+7),Người xác nhận".AsMemory(), ct);
        foreach (var x in rows)
        {
            var status = x.Status == "Unpaid" && x.DueDate < today ? "Overdue" : x.Status;
            var row = string.Join(',', Cell(x.InvoiceNo), Cell(x.StudentId.ToString()), Cell(names.GetValueOrDefault(x.StudentId)), Cell(x.ClassId.ToString()),
                x.Amount.ToString("0", CultureInfo.InvariantCulture), Cell(status), Cell(Local(x.IssuedAt)),
                Cell(x.DueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), Cell(x.PaidAt is { } p ? Local(p) : null),
                Cell(x.ConfirmedBy?.ToString()));
            await writer.WriteLineAsync(row.AsMemory(), ct);
        }
        await writer.FlushAsync(ct);
    }

    private static string Local(DateTime utc) =>
        new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToOffset(Vietnam).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    // RFC 4180 quoting plus a leading apostrophe so spreadsheets never evaluate a cell as a formula.
    internal static string Cell(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var trimmed = value.AsSpan().TrimStart();
        if ("\t\r\n".Contains(value[0]) || (!trimmed.IsEmpty && "=+-@＝＋－＠".Contains(trimmed[0])))
            value = "'" + value;
        return value.AsSpan().IndexOfAny(",\"\r\n") >= 0 || value[0] == '\'' ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }
}
