import { useCallback } from "react";
import { Link } from "react-router-dom";
import { getClass } from "./academic";
import { useRead } from "./academic-pages";
import { api, ApiError } from "./api";
import { ReadFeedback } from "./attendance-pages";
import { invoiceStatusLabel, type Invoice } from "./finance";
import { formatVnd } from "./format";

type TransferContext = {
    studentId: string;
    invoiceEnrollmentId: string;
    currentTuitionFee: number;
};

async function loadTransfer(enrollmentId: string, targetClassId?: string) {
    const [context, target] = await Promise.all([
        api<TransferContext>(`/enrollment/enrollments/${encodeURIComponent(enrollmentId)}/transfer-reconciliation`),
        targetClassId ? getClass(targetClassId) : null,
    ]);
    let invoice: Invoice | null;
    try {
        invoice = await api<Invoice>(`/finance/invoices/by-enrollment/${encodeURIComponent(context.invoiceEnrollmentId)}`);
    } catch (error) {
        if (!(error instanceof ApiError && error.status === 404)) throw error;
        invoice = null;
    }
    return { context, invoice, target };
}

export function TransferReconciliation({ enrollmentId, targetClassId }: {
    enrollmentId: string;
    targetClassId?: string;
}) {
    const load = useCallback(() => loadTransfer(enrollmentId, targetClassId), [enrollmentId, targetClassId]);
    const result = useRead(load);
    const data = result.data;

    return <div className="panel attendance-panel">
        <h3>Đối soát học phí chuyển lớp</h3>
        <ReadFeedback result={result} />
        {data && <TransferAmounts {...data} />}
        <p className="muted small">Số liệu chỉ dùng để đối soát. Hệ thống giữ nguyên hóa đơn gốc, không lập hóa đơn mới, thu thêm, bù trừ hoặc hoàn tiền khi chuyển lớp.</p>
    </div>;
}

function TransferAmounts({ context, invoice, target }: Awaited<ReturnType<typeof loadTransfer>>) {
    const classFee = target?.tuitionFee ?? context.currentTuitionFee;
    const lookup = new URLSearchParams({ studentId: context.studentId });
    const difference = invoice ? classFee - invoice.amount : null;

    return <>
        <dl className="academic-detail">
            <dt>Học phí lớp {target ? "đích" : "hiện tại"}</dt><dd>{formatVnd(classFee)}{target && ` · ${target.name}`}</dd>
            {invoice && <>
                <dt>Hóa đơn gốc</dt><dd>{invoice.invoiceNo} · {invoiceStatusLabel(invoice.status, invoice.isOverdue)}</dd>
                <dt>Số tiền hóa đơn gốc</dt><dd>{formatVnd(invoice.amount)}</dd>
                <dt>Đã thu</dt><dd>{formatVnd(invoice.status === "Paid" ? invoice.amount : 0)}</dd>
                <dt>Còn nợ</dt><dd>{formatVnd(invoice.status === "Unpaid" ? invoice.amount : 0)}</dd>
                <dt>So với hóa đơn gốc</dt>
                <dd>{difference === 0 ? "Không chênh lệch" : difference !== null &&
                    `${difference > 0 ? "Cao hơn" : "Thấp hơn"} ${formatVnd(Math.abs(difference))}`}</dd>
            </>}
        </dl>
        {!invoice && <p role="status">Chưa tìm thấy hóa đơn gốc. Chưa thể xác nhận đã thu, còn nợ hoặc chênh lệch học phí.</p>}
        <Link className="secondary inline" to={`/invoices?${lookup}`}>Xem hóa đơn của học viên</Link>
    </>;
}
