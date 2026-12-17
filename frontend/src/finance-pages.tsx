import { SearchableSelect } from "./searchable-select";
import { useCallback, useEffect, useMemo, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { ApiError, getSession, getSessionGeneration, identity } from "./api";
import { useRead } from "./academic-pages";
import { ClassSelect, useAction } from "./assignment-pages";
import { ReadFeedback } from "./attendance-pages";
import {
    canPayInvoice, canReadInvoices, exportInvoices, getInvoiceTotals, hasInvalidInvoiceFilters, invoiceSearch, invoiceStatusLabel, listInvoices, payInvoice,
    readInvoiceFilters,
} from "./finance";
import { formatDateOnly, formatVnDateTime, formatVnd } from "./format";
import { getManagedStudent, listManagedAccounts, type ManagedAccount } from "./identity";
import { ErrorMessage, PageHeading, Pager } from "./ui";

export function Invoices() {
    const [params] = useSearchParams();
    const action = useAction();
    const [revision, setRevision] = useState(0);
    const user = identity(getSession());
    if (!user) return null;
    if (!canReadInvoices(user.role))
        return <>
            <PageHeading title="Hóa đơn & học phí" subtitle="Hóa đơn được giáo vụ, quản trị viên và học viên liên quan xem." />
            <section className="panel"><p role="status">Tài khoản giáo viên không có quyền xem hóa đơn.</p></section>
        </>;
    // Học viên chỉ thấy hóa đơn của mình; bộ lọc trên URL chỉ áp dụng cho Staff/Admin.
    const search = user.role !== "Student" ? invoiceSearch(readInvoiceFilters(params)) : "";
    const invalid = user.role !== "Student" && hasInvalidInvoiceFilters(params);
    return <InvoiceWorkspace key={`${getSessionGeneration()}:${user.id}:${search}:${invalid}`} role={user.role}
        search={search} invalid={invalid} action={action} revision={revision} refresh={() => setRevision(value => value + 1)} />;
}

const statusOptions = [["Paid", "Đã thanh toán"], ["Unpaid", "Chưa thanh toán (gồm quá hạn)"], ["Overdue", "Quá hạn thanh toán"]] as const;
const studentLabel = (student: Pick<ManagedAccount, "fullName" | "studentCode" | "email">) =>
    `${student.fullName} · ${student.studentCode ?? "chưa có mã"} · ${student.email}`;

function InvoiceWorkspace({ role, search, invalid, action, revision, refresh }: {
    role: import("./api").Role; search: string; invalid: boolean;
    action: ReturnType<typeof useAction>; revision: number; refresh: () => void;
}) {
    const manager = role !== "Student";
    const [, setParams] = useSearchParams();
    const applied = useMemo(() => readInvoiceFilters(new URLSearchParams(search)), [search]);
    const [draft, setDraft] = useState(applied);
    const [labels, setLabels] = useState<Record<string, string>>({});
    const [lookupText, setLookupText] = useState("");
    const [searchedText, setSearchedText] = useState("");
    const [matches, setMatches] = useState<{ items: ManagedAccount[]; total: number; page: number; pageSize: number } | null>(null);
    const [page, setPage] = useState(1);
    const load = useCallback(() => invalid ? Promise.resolve(null) : listInvoices({ ...applied, page }), [invalid, applied, page, revision]);
    const result = useRead(load);
    const loadTotals = useCallback(() => manager && !invalid ? getInvoiceTotals(applied) : Promise.resolve(null), [manager, invalid, applied, revision]);
    const totals = useRead(loadTotals);
    const lookup = useAction();
    const exporter = useAction();
    const [confirming, setConfirming] = useState("");
    const [notice, setNotice] = useState("");
    const data = result.data;
    // Học viên đến từ liên kết sâu (?studentId=): lấy tên để hiển thị thay vì chỉ có UUID.
    useEffect(() => {
        if (!manager || !applied.studentId || labels[applied.studentId]) return;
        const controller = new AbortController();
        getManagedStudent(applied.studentId, controller.signal)
            .then((student) => setLabels((previous) => ({ ...previous, [student.id]: studentLabel(student) })))
            .catch(() => undefined);
        return () => controller.abort();
    }, [manager, applied.studentId]);
    const conflict = action.error instanceof ApiError && action.error.status === 409;
    const findStudents = (text: string, nextPage: number) => {
        const q = text.trim();
        void lookup.run((signal) => listManagedAccounts("students", { q, page: nextPage }, signal), value => {
            setSearchedText(q);
            setMatches(value);
        });
    };
    const set = (change: Partial<typeof draft>) => setDraft((previous) => ({ ...previous, ...change }));
    const draftStudent = draft.studentId ? labels[draft.studentId] ?? draft.studentId : "";
    return (
        <>
            <PageHeading title={manager ? "Hóa đơn & học phí" : "Học phí của tôi"} subtitle={manager ? "Tra cứu, lọc, xuất báo cáo hóa đơn và xác nhận học viên đã thanh toán." : "Thanh toán trước hoặc trong ngày đến hạn. Nếu đã quá hạn, liên hệ Giáo vụ để được hướng dẫn."} />
            <section className="panel">
                {manager && <form className="academic-filters" onSubmit={(event) => {
                    event.preventDefault();
                    if (action.busy) return;
                    setParams(new URLSearchParams(invoiceSearch(draft)));
                }}>
                    <div className="academic-field">
                        <label htmlFor="invoice-student-search">Tìm học viên (tên hoặc mã)</label>
                        <input id="invoice-student-search" value={lookupText} maxLength={200} onChange={(event) => setLookupText(event.target.value)}
                            onKeyDown={(event) => { if (event.key === "Enter" && !event.nativeEvent.isComposing) { event.preventDefault(); findStudents(lookupText, 1); } }} />
                        <button type="button" className="secondary" disabled={lookup.busy} onClick={() => findStudents(lookupText, 1)}>{lookup.busy ? "Đang tìm…" : "Tìm học viên"}</button>
                        <ErrorMessage error={lookup.error} />
                        {matches && (matches.items.length === 0
                            ? <p role="status">Không tìm thấy học viên phù hợp.</p>
                            : <>
                                <label htmlFor="invoice-student-result">Chọn một học viên</label>
                                <SearchableSelect id="invoice-student-result" value="" onChange={(event) => {
                                    const student = matches.items.find((item) => item.id === event.target.value);
                                    if (!student) return;
                                    setLabels((previous) => ({ ...previous, [student.id]: studentLabel(student) }));
                                    set({ studentId: student.id });
                                }}>
                                    <option value="">— Chọn trong {matches.items.length} kết quả —</option>
                                    {matches.items.map((item) => <option key={item.id} value={item.id}>{studentLabel(item)}</option>)}
                                </SearchableSelect>
                                <Pager page={matches.page} pageSize={matches.pageSize} total={matches.total} change={(next) => findStudents(searchedText, next)} label="Phân trang kết quả học viên" disabled={lookup.busy} />
                            </>)}
                        <div className="academic-actions" role="status">{draftStudent ? <><span>Học viên đang chọn: <strong>{draftStudent}</strong></span><button type="button" className="secondary" onClick={() => set({ studentId: "" })}>Bỏ chọn</button></> : "Tất cả học viên"}</div>
                    </div>
                    <ClassSelect id="invoice-class" value={draft.classId} allLabel="Tất cả lớp" onChange={(classId) => set({ classId })} />
                    <div className="academic-field">
                        <label htmlFor="invoice-status">Trạng thái</label>
                        <SearchableSelect id="invoice-status" value={draft.status} onChange={(event) => set({ status: event.target.value as typeof draft.status })}>
                            <option value="">Tất cả trạng thái</option>
                            {statusOptions.map(([value, label]) => <option key={value} value={value}>{label}</option>)}
                        </SearchableSelect>
                    </div>
                    <div className="academic-field">
                        <label htmlFor="invoice-month">Tháng (giờ Việt Nam)</label>
                        <input id="invoice-month" type="month" min="2000-01" max="2100-12" value={draft.month} onChange={(event) => set({ month: event.target.value, dateBasis: event.target.value ? draft.dateBasis : "" })} />
                    </div>
                    <div className="academic-field">
                        <label htmlFor="invoice-basis">Tính tháng theo</label>
                        <SearchableSelect id="invoice-basis" value={draft.dateBasis} disabled={!draft.month} onChange={(event) => set({ dateBasis: event.target.value as typeof draft.dateBasis })}>
                            <option value="">Ngày phát hành hóa đơn</option>
                            <option value="Paid">Ngày thanh toán (thực thu)</option>
                        </SearchableSelect>
                    </div>
                    <button className="primary" disabled={action.busy}>Lọc hóa đơn</button>
                    <button type="button" className="secondary" disabled={action.busy} onClick={() => {
                        const empty = new URLSearchParams();
                        setDraft(readInvoiceFilters(empty)); setLookupText(""); setMatches(null); setParams(empty);
                    }}>Xóa bộ lọc</button>
                    <button type="button" className="secondary" disabled={invalid || action.busy || exporter.busy || invoiceSearch(draft) !== search} onClick={() => {
                        setNotice("");
                        void exporter.run(signal => exportInvoices(applied, signal), ({ blob, fileName }) => {
                            const url = URL.createObjectURL(blob);
                            const link = document.createElement("a");
                            link.href = url; link.download = fileName;
                            document.body.append(link); link.click(); link.remove();
                            setTimeout(() => URL.revokeObjectURL(url), 1000);
                            setNotice("Đã xuất CSV theo bộ lọc đang áp dụng.");
                        });
                    }}>{exporter.busy ? "Đang xuất…" : "Xuất CSV (theo bộ lọc đang áp dụng)"}</button>
                </form>}
                {manager && <>
                    {invalid && <p className="error" role="alert">Liên kết chứa bộ lọc không hợp lệ. Hãy kiểm tra lại các bộ lọc, sau đó bấm “Lọc hóa đơn” hoặc “Xóa bộ lọc”.</p>}
                    <ErrorMessage error={exporter.error} />
                    <ReadFeedback result={totals} />
                    {totals.data && <dl className="academic-metrics" aria-label="Tổng hợp theo bộ lọc">
                        <div><dt>Số hóa đơn</dt><dd>{totals.data.count}</dd></div>
                        <div><dt>Tổng giá trị</dt><dd>{formatVnd(totals.data.amount)}</dd></div>
                        <div><dt>Đã thu</dt><dd>{formatVnd(totals.data.collected)}</dd></div>
                        <div><dt>Chưa thu</dt><dd>{formatVnd(totals.data.outstanding)}</dd><dd className="metric-comparison">Trong đó quá hạn: {formatVnd(totals.data.overdue)}</dd></div>
                    </dl>}
                </>}
                {notice && <p className="notice" role="status">{notice}</p>}
                {conflict
                    ? <div className="error" role="alert"><strong>Hóa đơn đã được xác nhận thanh toán trước đó. Hãy tải lại danh sách.</strong>
                        <button type="button" className="secondary" onClick={() => { void action.run(async () => undefined, refresh); }}>Tải lại danh sách</button></div>
                    : <ErrorMessage error={action.error} />}
                <ReadFeedback result={result} />
                {data && <>
                    {data.items.length === 0 && <p>Chưa có hóa đơn nào.</p>}
                    {data.items.length > 0 && <div className="academic-table-scroll" role="region" tabIndex={0} aria-label="Bảng hóa đơn">
                        <table className="academic-data-table">
                            <caption>Hóa đơn học phí (tiền VND, giờ Việt Nam UTC+7)</caption>
                            <thead><tr>
                                <th scope="col">Số hóa đơn</th>{manager && <th scope="col">Học viên</th>}<th scope="col">Lớp</th><th scope="col">Số tiền</th>
                                <th scope="col">Hạn thanh toán</th><th scope="col">Trạng thái</th><th scope="col">Thanh toán lúc</th>{manager && <th scope="col">Thao tác</th>}
                            </tr></thead>
                            <tbody>{data.items.map((item) => {
                                return <tr key={item.id}>
                                    <th scope="row">{item.invoiceNo}<br /><span className="small muted">Phát hành {formatVnDateTime(item.issuedAtUtc)}</span></th>
                                    {manager && <td>{labels[item.studentId] ?? item.studentName ?? item.studentId}</td>}
                                    <td><Link className="accent" to={`/classes/${item.classId}`}>Xem lớp</Link></td>
                                    <td>{formatVnd(item.amount)}</td>
                                    <td>{formatDateOnly(item.dueDate)}</td>
                                    <td><span className="pill">{invoiceStatusLabel(item.status, item.isOverdue)}</span></td>
                                    <td>{formatVnDateTime(item.paidAtUtc)}</td>
                                    {manager && <td>{canPayInvoice(role, item)
                                        ? confirming === item.id
                                            ? <div className="academic-actions">
                                                {item.isOverdue && <p className="small">Hóa đơn đã quá hạn. Chỉ xác nhận nếu trung tâm đã thực nhận học phí.</p>}
                                                <button type="button" className="primary" disabled={action.busy} onClick={() => void action.run(() => payInvoice(item.id), (updated) => {
                                                    setConfirming("");
                                                    if ((applied.status === "Unpaid" || applied.status === "Overdue") &&
                                                        data.items.length === 1 && page > 1) setPage(page - 1);
                                                     refresh();
                                                    setNotice(`Đã xác nhận thanh toán hóa đơn ${updated.invoiceNo}.`);
                                                })}>{action.busy ? "Đang xác nhận…" : item.isOverdue ? "Xác nhận đã thu muộn" : "Xác nhận đã thu"}</button>
                                                <button type="button" className="secondary" disabled={action.busy} onClick={() => setConfirming("")}>Hủy</button>
                                            </div>
                                            : <button type="button" className="secondary" disabled={action.busy} onClick={() => { setNotice(""); setConfirming(item.id); }}>Xác nhận thanh toán</button>
                                        : "—"}</td>}
                                </tr>;
                            })}</tbody>
                        </table>
                    </div>}
                    <Pager page={data.page} pageSize={data.pageSize} total={data.total} change={setPage} label="Phân trang hóa đơn" disabled={action.busy} />
                </>}
            </section>
        </>
    );
}
