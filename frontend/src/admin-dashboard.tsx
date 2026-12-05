import { Link } from "react-router-dom";
import { listClasses } from "./academic";
import { useRead } from "./academic-pages";
import { api } from "./api";
import { ReadFeedback } from "./attendance-pages";
import { invoiceLink } from "./finance";
import { formatVnd } from "./format";

type FinanceDashboardSummary = {
    month: string;
    asOfDate: string;
    tuition: { collected: number; outstanding: number; overdue: number };
};

async function loadDashboard() {
    for (let attempt = 0; attempt < 2; attempt++) {
        const [enrollment, classes, finance] = await Promise.all([
            api<{ activeStudents: number; asOfDate: string }>("/enrollment/enrollments/dashboard-summary"),
            listClasses({ status: "Ongoing", pageSize: 1 }),
            api<FinanceDashboardSummary>("/finance/invoices/dashboard-summary"),
        ]);
        if (enrollment.asOfDate === finance.asOfDate && classes.asOfDate === finance.asOfDate) {
            return { activeStudents: enrollment.activeStudents, activeClasses: classes.total, ...finance };
        }
    }
    throw new Error("Các số liệu chưa cùng ngày thống kê. Vui lòng tải lại.");
}

const count = new Intl.NumberFormat("vi-VN");

export function AdminDashboard() {
    const result = useRead(loadDashboard);
    const data = result.data;

    return (
        <section className="panel attendance-panel admin-dashboard" aria-labelledby="admin-dashboard-heading">
            <h2 id="admin-dashboard-heading">Thống kê trung tâm</h2>
            <ReadFeedback result={result} />
            {data && (
                <dl className="academic-metrics">
                    <div>
                        <dt>Học viên đang học</dt>
                        <dd>{count.format(data.activeStudents)}</dd>
                    </div>
                    <div>
                        <dt>Lớp đang hoạt động</dt>
                        <dd>{count.format(data.activeClasses)}</dd>
                    </div>
                    <div>
                        <dt>Học phí thực thu tháng {data.month.split("-").reverse().join("/")}</dt>
                        <dd>{formatVnd(data.tuition.collected)}</dd>
                        <dd className="metric-comparison"><Link className="accent" to={invoiceLink({ status: "Paid", month: data.month, dateBasis: "Paid" })}>Xem hóa đơn đã thu</Link></dd>
                    </div>
                    <div>
                        <dt>Công nợ học phí</dt>
                        <dd>{formatVnd(data.tuition.outstanding)}</dd>
                        <dd className="metric-comparison"><Link className="accent" to={invoiceLink({ status: "Unpaid" })}>Xem hóa đơn chưa thu</Link></dd>
                        <dd className="metric-comparison">Trong đó quá hạn: {formatVnd(data.tuition.overdue)} · <Link className="accent" to={invoiceLink({ status: "Overdue" })}>Xem hóa đơn quá hạn</Link></dd>
                    </div>
                </dl>
            )}
        </section>
    );
}
