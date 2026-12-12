import { useCallback, useState, type ReactNode } from "react";
import { Link } from "react-router-dom";
import { useRead } from "./academic-pages";
import { AttendanceSummary, ReadFeedback } from "./attendance-pages";
import { getAttendanceSummary } from "./attendance";
import { enrollmentStatusLabel, listStudentEnrollments } from "./enrollment";
import { getStudentTuitionSummary, invoiceStatusLabel, listInvoices } from "./finance";
import { formatDateOnly, formatVnDateTime, formatVnd } from "./format";
import { listWarnings, warningLabel } from "./monitoring";
import { Pager } from "./ui";

function DossierSection({ id, title, children }: { id: string; title: string; children: ReactNode }) {
    return <section aria-labelledby={id}><h3 id={id}>{title}</h3>{children}</section>;
}

export function StudentDossier({ studentId }: { studentId: string }) {
    return <>
        <EnrollmentHistory studentId={studentId} />
        <AttendanceOverview studentId={studentId} />
        <WarningHistory studentId={studentId} />
        <TuitionOverview studentId={studentId} />
    </>;
}

function EnrollmentHistory({ studentId }: { studentId: string }) {
    const [page, setPage] = useState(1);
    const load = useCallback(() => listStudentEnrollments(studentId, page), [studentId, page]);
    const result = useRead(load);
    const data = result.data;
    return <DossierSection id="student-enrollments-heading" title="Lịch sử ghi danh và lớp học">
        <ReadFeedback result={result} />
        {data && <>
            {data.items.length === 0 && <p>Học viên chưa có ghi danh nào.</p>}
            {data.items.length > 0 && <div className="academic-table-scroll" role="region" tabIndex={0} aria-label="Bảng lịch sử ghi danh">
                <table className="academic-data-table">
                    <thead><tr><th scope="col">Lớp</th><th scope="col">Thời gian học</th><th scope="col">Ngày ghi danh</th>
                        <th scope="col">Học phí</th><th scope="col">Trạng thái</th><th scope="col">Quyền học tập</th></tr></thead>
                    <tbody>{data.items.map(item => <tr key={item.id}>
                        <th scope="row"><Link className="accent" to={`/classes/${item.classId}`}>{item.classCode}</Link></th>
                        <td>{formatDateOnly(item.startDate)} – {formatDateOnly(item.endDate)}</td>
                        <td>{formatVnDateTime(item.enrolledAtUtc)}</td>
                        <td>{formatVnd(item.tuitionFee)}</td>
                        <td><span className="pill">{enrollmentStatusLabel(item.status)}</span></td>
                        <td>{item.isActive ? "Đang mở" : "Đã ngừng"}</td>
                    </tr>)}</tbody>
                </table>
            </div>}
            <Pager page={data.page} pageSize={data.pageSize} total={data.total} change={setPage} label="Phân trang lịch sử ghi danh" />
        </>}
    </DossierSection>;
}

function AttendanceOverview({ studentId }: { studentId: string }) {
    const load = useCallback(() => getAttendanceSummary({ studentId }), [studentId]);
    const result = useRead(load);
    return <DossierSection id="student-attendance-heading" title="Điểm danh">
        <ReadFeedback result={result} />
        {result.data && <AttendanceSummary data={result.data} />}
    </DossierSection>;
}

function WarningHistory({ studentId }: { studentId: string }) {
    const [page, setPage] = useState(1);
    const load = useCallback(() => listWarnings({ studentId, page, pageSize: 5 }), [studentId, page]);
    const result = useRead(load);
    const data = result.data;
    return <DossierSection id="student-warnings-heading" title="Cảnh báo học tập">
        <ReadFeedback result={result} />
        {data && <>
            <p role="status">{data.total ? `${data.total} cảnh báo` : "Học viên chưa có cảnh báo học tập nào."}</p>
            <ul className="catalog-list">
                {data.items.map(item => <li key={item.id}>
                    <span className="pill">{warningLabel(item.warningType)}</span>
                    <p>{item.message}</p>
                    <p className="small muted">Phát sinh lúc <time dateTime={item.issuedAtUtc}>{formatVnDateTime(item.issuedAtUtc)}</time> (UTC+7)</p>
                    <Link className="secondary inline" to={`/classes/${item.classId}`}>Xem lớp</Link>
                </li>)}
            </ul>
            <Pager page={data.page} pageSize={data.pageSize} total={data.total} change={setPage} label="Phân trang cảnh báo của học viên" />
        </>}
    </DossierSection>;
}

function TuitionOverview({ studentId }: { studentId: string }) {
    const [page, setPage] = useState(1);
    const loadSummary = useCallback(() => getStudentTuitionSummary(studentId), [studentId]);
    const loadInvoices = useCallback(() => listInvoices({ studentId, page, pageSize: 5, status: "Unpaid" }), [studentId, page]);
    const summary = useRead(loadSummary);
    const invoices = useRead(loadInvoices);
    const data = invoices.data;
    return <DossierSection id="student-tuition-heading" title="Học phí còn nợ">
        <ReadFeedback result={summary} />
        {summary.data && <p>Còn nợ <strong>{formatVnd(summary.data.tuition.outstanding)}</strong>, trong đó quá hạn {formatVnd(summary.data.tuition.overdue)}.</p>}
        <ReadFeedback result={invoices} />
        {data && <>
            {data.total === 0 && <p>Học viên không còn hóa đơn chưa thanh toán.</p>}
            {data.items.length > 0 && <div className="academic-table-scroll" role="region" tabIndex={0} aria-label="Bảng hóa đơn chưa thanh toán">
                <table className="academic-data-table">
                    <thead><tr><th scope="col">Số hóa đơn</th><th scope="col">Lớp</th><th scope="col">Số tiền</th><th scope="col">Hạn thanh toán</th><th scope="col">Trạng thái</th></tr></thead>
                    <tbody>{data.items.map(invoice => <tr key={invoice.id}>
                        <th scope="row">{invoice.invoiceNo}</th>
                        <td><Link className="accent" to={`/classes/${invoice.classId}`}>Xem lớp<span className="sr-only"> của hóa đơn {invoice.invoiceNo}</span></Link></td>
                        <td>{formatVnd(invoice.amount)}</td><td>{formatDateOnly(invoice.dueDate)}</td>
                        <td><span className="pill">{invoiceStatusLabel(invoice.status, invoice.isOverdue)}</span></td>
                    </tr>)}</tbody>
                </table>
            </div>}
            <Pager page={data.page} pageSize={data.pageSize} total={data.total} change={setPage} label="Phân trang hóa đơn chưa thanh toán" />
        </>}
    </DossierSection>;
}
