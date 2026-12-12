import { api, apiBlob, ApiError, type Role } from "./api";
import { isAcademicId } from "./academic";
import type { Page } from "./attendance";

export type Invoice = {
    id: string; invoiceNo: string; enrollmentId: string; studentId: string; classId: string; amount: number;
    status: "Unpaid" | "Paid"; issuedAtUtc: string; dueDate: string; paidAtUtc: string | null; confirmedBy: string | null;
    isOverdue: boolean;
    studentName?: string | null;
};
export const invoiceStatusLabel = (status: string, isOverdue = false) =>
    status === "Unpaid" && isOverdue ? "Quá hạn thanh toán" : ({ Unpaid: "Chưa thanh toán", Paid: "Đã thanh toán" } as Record<string, string>)[status] ?? status;
// Chỉ Staff/Admin xác nhận thanh toán; hóa đơn đã trả không có thao tác (máy chủ trả 409 nếu gọi lại).
export const canPayInvoice = (role: Role, invoice: Pick<Invoice, "status">) => (role === "Staff" || role === "Admin") && invoice.status === "Unpaid";
export const canReadInvoices = (role: Role) => role !== "Teacher";

// Bộ lọc báo cáo hóa đơn, cũng là hợp đồng tham số URL của trang /invoices và của API.
// status: Unpaid gồm cả Overdue. month (yyyy-MM, giờ Việt Nam) áp dụng theo dateBasis: Issued (ngày phát hành) hoặc Paid (ngày thanh toán).
export const invoiceStatusFilters = ["Paid", "Unpaid", "Overdue"] as const;
export type InvoiceFilters = {
    studentId?: string; classId?: string; status?: (typeof invoiceStatusFilters)[number] | ""; month?: string; dateBasis?: "Issued" | "Paid" | "";
};
export type InvoiceTotals = { count: number; amount: number; collected: number; outstanding: number; overdue: number };

export const invoiceMonthPattern = /^(?:20\d{2}|2100)-(0[1-9]|1[0-2])$/;

// Giá trị lạ trên URL bị bỏ qua, không gửi lên máy chủ.
export function readInvoiceFilters(params: URLSearchParams): Required<InvoiceFilters> {
    const status = params.get("status") ?? "";
    const month = params.get("month") ?? "";
    const studentId = params.get("studentId") ?? "";
    const classId = params.get("classId") ?? "";
    return {
        studentId: isAcademicId(studentId) ? studentId : "",
        classId: isAcademicId(classId) ? classId : "",
        status: (invoiceStatusFilters as readonly string[]).includes(status) ? status as Required<InvoiceFilters>["status"] : "",
        month: invoiceMonthPattern.test(month) ? month : "",
        dateBasis: invoiceMonthPattern.test(month) && params.get("dateBasis") === "Paid" ? "Paid" : "",
    };
}

export function hasInvalidInvoiceFilters(params: URLSearchParams) {
    const parsed = readInvoiceFilters(params);
    const keys = Object.keys(parsed) as (keyof InvoiceFilters)[];
    const supplied = [...params.keys()];
    return keys.some(key => {
        if (supplied.some(name => name !== key && name.toLowerCase() === key.toLowerCase())) return true;
        const values = params.getAll(key);
        if (values.length !== 1) return values.length > 1;
        const value = values[0];
        if (key === "dateBasis" && value === "Issued") return !parsed.month;
        return value !== "" && !parsed[key];
    });
}

function appendFilters(parameters: URLSearchParams, query: InvoiceFilters) {
    if (query.studentId?.trim()) parameters.set("studentId", query.studentId.trim());
    if (query.classId?.trim()) parameters.set("classId", query.classId.trim());
    if (query.status) parameters.set("status", query.status);
    if (query.month) {
        parameters.set("month", query.month);
        if (query.dateBasis) parameters.set("dateBasis", query.dateBasis);
    }
    return parameters;
}
export const invoiceSearch = (filters: InvoiceFilters) => appendFilters(new URLSearchParams(), filters).toString();
export function invoiceLink(filters: InvoiceFilters) {
    const search = invoiceSearch(filters);
    return search ? `/invoices?${search}` : "/invoices";
}

export function listInvoices(query: InvoiceFilters & { page?: number; pageSize?: number } = {}) {
    const parameters = new URLSearchParams({ page: String(query.page ?? 1), pageSize: String(query.pageSize ?? 10) });
    return api<Page<Invoice>>(`/finance/invoices?${appendFilters(parameters, query)}`);
}
// Tổng tính ở máy chủ trên toàn bộ kết quả khớp bộ lọc (chỉ Staff/Admin).
export const getInvoiceTotals = (filters: InvoiceFilters) =>
    api<InvoiceTotals>(`/finance/invoices/summary?${appendFilters(new URLSearchParams(), filters)}`);

// Công nợ/thực thu tháng hiện tại của một học viên, tính ở máy chủ (cùng mốc cắt với thống kê quản trị; chỉ Staff/Admin).
export type TuitionSummary = { month: string; asOfDate: string; tuition: { collected: number; outstanding: number; overdue: number } };
export const getStudentTuitionSummary = (studentId: string) =>
    api<TuitionSummary>(`/finance/invoices/tuition-summary?studentId=${encodeURIComponent(studentId)}`);

export async function exportInvoices(filters: InvoiceFilters, signal: AbortSignal) {
    try {
        const { blob, headers } = await apiBlob(`/finance/invoices/export?${invoiceSearch(filters)}`, signal);
        const fileName = /filename="?(invoices-\d{8}-\d{4}\.csv)"?/i.exec(headers.get("Content-Disposition") ?? "")?.[1] ?? "hoa-don.csv";
        return { blob, fileName };
    } catch (error) {
        if (error instanceof ApiError && error.status === 422)
            throw new ApiError(422, "Kết quả vượt giới hạn 50.000 hóa đơn. Hãy thu hẹp bộ lọc rồi xuất lại.");
        throw error;
    }
}
export const payInvoice = (id: string) => api<Invoice>(`/finance/invoices/${encodeURIComponent(id)}/pay`, { method: "POST" });
