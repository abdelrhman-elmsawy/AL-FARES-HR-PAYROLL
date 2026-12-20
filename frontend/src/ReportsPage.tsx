import { useCallback, useState } from "react";
import { Download, FileBarChart, RefreshCw } from "lucide-react";
import { ApiError, apiRequest } from "./api";

type ReportKind = "attendance" | "finance" | "payroll";
type AttendanceRow = {
  id: string; employeeId: string; employeeCode: string; employeeName: string;
  workDate: string; checkInUtc: string | null; checkOutUtc: string | null;
  status: "present" | "late" | "absent" | "leave" | "holiday" | "restDay" | "incomplete";
  scheduledStartLocal: string | null; scheduledEndLocal: string | null;
};
type FinanceRow = {
  id: string; employeeCode: string; employeeName: string;
  type: "advance" | "withdrawal" | "deduction" | "bonus" | "advanceRepayment" | "adjustment" | "reversal";
  amount: number; status: "pending" | "approved" | "rejected" | "reversed";
  transactionDateUtc: string; description: string;
};
type PayrollRow = {
  id: string; startsOn: string; endsOn: string;
  status: "draft" | "calculated" | "reviewed" | "approved" | "partiallyPaid" | "paid" | "cancelled";
  employeeCount: number; grossEarnings: number; totalDeductions: number;
  netPayable: number; paidAmount: number;
};

function cairoDate() {
  const parts = new Intl.DateTimeFormat("en-CA", {
    timeZone: "Africa/Cairo", year: "numeric", month: "2-digit", day: "2-digit"
  }).formatToParts(new Date());
  const values = Object.fromEntries(parts.map(part => [part.type, part.value]));
  return values.year + "-" + values.month + "-" + values.day;
}
function formatTime(value: string | null) {
  return value ? new Intl.DateTimeFormat("ar-EG", {
    timeZone: "Africa/Cairo", hour: "2-digit", minute: "2-digit"
  }).format(new Date(value)) : "—";
}
function money(value: number) {
  return value.toLocaleString("ar-EG", { minimumFractionDigits: 2, maximumFractionDigits: 2 }) + " ج.م";
}
function statusLabel(value: string) {
  const labels: Record<string, string> = {
    present: "حاضر", late: "متأخر", absent: "غائب", leave: "إجازة",
    holiday: "عطلة", restDay: "راحة", incomplete: "غير مكتمل",
    pending: "معلق", approved: "معتمد", rejected: "مرفوض", reversed: "معكوس",
    draft: "مسودة", calculated: "تم الحساب", reviewed: "تمت المراجعة",
    partiallyPaid: "مدفوع جزئيًا", paid: "مدفوع", cancelled: "ملغي"
  };
  return labels[value] ?? value;
}
function financeTypeLabel(value: FinanceRow["type"]) {
  const labels: Record<FinanceRow["type"], string> = {
    advance: "سلفة", withdrawal: "مسحوب", deduction: "خصم",
    bonus: "مكافأة", advanceRepayment: "تسوية سلفة",
    adjustment: "تسوية يدوية", reversal: "عكس حركة"
  };
  return labels[value];
}
function csvValue(value: unknown) {
  const text = value === null || value === undefined ? "" : String(value);
  return '"' + text.replace(/"/g, '""') + '"';
}
function downloadCsv(fileName: string, headers: string[], rows: unknown[][]) {
  const csv = "\uFEFF" + [headers, ...rows].map(row => row.map(csvValue).join(",")).join("\r\n");
  const blob = new Blob([csv], { type: "text/csv;charset=utf-8;" });
  const url = URL.createObjectURL(blob);
  const anchor = document.createElement("a");
  anchor.href = url;
  anchor.download = fileName;
  document.body.appendChild(anchor);
  anchor.click();
  anchor.remove();
  URL.revokeObjectURL(url);
}

export default function ReportsPage({ token }: { token: string }) {
  const [kind, setKind] = useState<ReportKind>("attendance");
  const [from, setFrom] = useState(cairoDate);
  const [to, setTo] = useState(cairoDate);
  const [attendanceRows, setAttendanceRows] = useState<AttendanceRow[]>([]);
  const [financeRows, setFinanceRows] = useState<FinanceRow[]>([]);
  const [payrollRows, setPayrollRows] = useState<PayrollRow[]>([]);
  const [loading, setLoading] = useState(false);
  const [loaded, setLoaded] = useState(false);
  const [error, setError] = useState("");

  const loadReport = useCallback(async () => {
    if (from > to) {
      setError("تاريخ البداية لا يمكن أن يكون بعد تاريخ النهاية.");
      return;
    }
    setLoading(true);
    setError("");
    setLoaded(false);
    try {
      const params = "?from=" + encodeURIComponent(from) + "&to=" + encodeURIComponent(to);
      if (kind === "attendance") {
        setAttendanceRows(await apiRequest<AttendanceRow[]>("/api/attendance/report" + params, token));
      } else if (kind === "finance") {
        setFinanceRows(await apiRequest<FinanceRow[]>("/api/finance/transactions" + params, token));
      } else {
        const periods = await apiRequest<PayrollRow[]>("/api/payroll/periods", token);
        setPayrollRows(periods.filter(item => item.startsOn <= to && item.endsOn >= from));
      }
      setLoaded(true);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تحميل التقرير.");
    } finally {
      setLoading(false);
    }
  }, [from, to, kind, token]);

  function exportReport() {
    if (kind === "attendance") {
      downloadCsv("attendance-report.csv",
        ["التاريخ", "كود العامل", "اسم العامل", "الحضور", "الانصراف", "بداية الدوام", "نهاية الدوام", "الحالة"],
        attendanceRows.map(row => [
          row.workDate, row.employeeCode, row.employeeName, formatTime(row.checkInUtc),
          formatTime(row.checkOutUtc), row.scheduledStartLocal ?? "",
          row.scheduledEndLocal ?? "", statusLabel(row.status)
        ]));
    } else if (kind === "finance") {
      downloadCsv("financial-transactions-report.csv",
        ["التاريخ", "كود العامل", "اسم العامل", "النوع", "القيمة بالجنيه", "الحالة", "البيان"],
        financeRows.map(row => [
          row.transactionDateUtc, row.employeeCode, row.employeeName,
          financeTypeLabel(row.type), row.amount, statusLabel(row.status), row.description
        ]));
    } else {
      downloadCsv("payroll-periods-report.csv",
        ["من", "إلى", "الحالة", "عدد العاملين", "إجمالي الأجور", "إجمالي الخصومات", "صافي المستحق", "المدفوع", "المتبقي"],
        payrollRows.map(row => [
          row.startsOn, row.endsOn, statusLabel(row.status), row.employeeCount,
          row.grossEarnings, row.totalDeductions, row.netPayable,
          row.paidAmount, row.netPayable - row.paidAmount
        ]));
    }
  }

  const count = kind === "attendance" ? attendanceRows.length
    : kind === "finance" ? financeRows.length : payrollRows.length;

  return (
    <>
      <div className="schedule-intro">
        <div>
          <p className="eyebrow">الإدارة والتحليل</p>
          <h2>التقارير والتصدير</h2>
          <p className="muted">اعرض تقارير الحضور والحركات المالية وفترات الرواتب، ثم صدّر النتائج إلى CSV لفتحها في Excel.</p>
        </div>
        <div className="schedule-summary">
          <div><span><FileBarChart size={17} /></span><strong>{loaded ? count.toLocaleString("ar-EG") : "—"}</strong><small>سجل في التقرير</small></div>
        </div>
      </div>
      <section className="panel schedule-panel">
        <div className="schedule-panel-heading"><div><h3>إعداد التقرير</h3><p>اختر نوع البيانات والفترة الزمنية.</p></div></div>
        <div className="report-filters">
          <div className="form-field">
            <label htmlFor="report-kind">نوع التقرير</label>
            <select id="report-kind" value={kind} onChange={event => { setKind(event.target.value as ReportKind); setLoaded(false); }}>
              <option value="attendance">الحضور والانصراف</option>
              <option value="finance">الدفتر المالي</option>
              <option value="payroll">فترات الرواتب</option>
            </select>
          </div>
          <div className="form-field"><label htmlFor="report-from">من تاريخ</label><input id="report-from" type="date" value={from} onChange={event => { setFrom(event.target.value); setLoaded(false); }} /></div>
          <div className="form-field"><label htmlFor="report-to">إلى تاريخ</label><input id="report-to" type="date" min={from} value={to} onChange={event => { setTo(event.target.value); setLoaded(false); }} /></div>
          <div className="report-actions">
            <button type="button" className="primary-button" onClick={() => void loadReport()} disabled={loading}>
              <RefreshCw size={15} /> {loading ? "جارٍ إعداد التقرير..." : "عرض التقرير"}
            </button>
            <button type="button" className="secondary-button" onClick={exportReport} disabled={!loaded || count === 0}>
              <Download size={15} /> تصدير CSV
            </button>
          </div>
        </div>
        {error && <div className="inline-error" role="alert">{error}</div>}
      </section>
      <section className="panel report-results-panel">
        <div className="leave-list-heading"><div><h3>نتائج التقرير</h3><p>{from} — {to} · {loaded ? count.toLocaleString("ar-EG") + " سجل" : "لم يتم تحميل البيانات بعد"}</p></div></div>
        {!loaded ? (
          <div className="schedule-empty"><FileBarChart size={24} /><strong>اختر التقرير ثم اضغط عرض التقرير</strong><p>يمكن تصدير النتائج بعد تحميلها.</p></div>
        ) : count === 0 ? (
          <div className="schedule-empty"><FileBarChart size={24} /><strong>لا توجد بيانات في الفترة المحددة</strong><p>جرّب فترة زمنية مختلفة.</p></div>
        ) : (
          <div className="table-wrap">
            {kind === "attendance" && <table className="leave-table">
              <thead><tr><th>التاريخ</th><th>العامل</th><th>الحضور</th><th>الانصراف</th><th>بداية الدوام</th><th>الحالة</th></tr></thead>
              <tbody>{attendanceRows.map(row => <tr key={row.id}>
                <td>{row.workDate}</td><td><strong>{row.employeeName}</strong><small>{row.employeeCode}</small></td>
                <td>{formatTime(row.checkInUtc)}</td><td>{formatTime(row.checkOutUtc)}</td>
                <td>{row.scheduledStartLocal?.slice(0, 5) ?? "—"}</td><td>{statusLabel(row.status)}</td>
              </tr>)}</tbody>
            </table>}
            {kind === "finance" && <table className="leave-table">
              <thead><tr><th>التاريخ</th><th>العامل</th><th>النوع</th><th>القيمة</th><th>الحالة</th><th>البيان</th></tr></thead>
              <tbody>{financeRows.map(row => <tr key={row.id}>
                <td>{new Date(row.transactionDateUtc).toLocaleDateString("ar-EG")}</td>
                <td><strong>{row.employeeName}</strong><small>{row.employeeCode}</small></td>
                <td>{financeTypeLabel(row.type)}</td><td>{money(row.amount)}</td><td>{statusLabel(row.status)}</td><td>{row.description}</td>
              </tr>)}</tbody>
            </table>}
            {kind === "payroll" && <table className="leave-table">
              <thead><tr><th>الفترة</th><th>الحالة</th><th>العاملون</th><th>إجمالي الأجور</th><th>الخصومات</th><th>صافي المستحق</th><th>المدفوع</th><th>المتبقي</th></tr></thead>
              <tbody>{payrollRows.map(row => <tr key={row.id}>
                <td>{row.startsOn} — {row.endsOn}</td><td>{statusLabel(row.status)}</td>
                <td>{row.employeeCount}</td><td>{money(row.grossEarnings)}</td><td>{money(row.totalDeductions)}</td>
                <td>{money(row.netPayable)}</td><td>{money(row.paidAmount)}</td><td>{money(row.netPayable - row.paidAmount)}</td>
              </tr>)}</tbody>
            </table>}
          </div>
        )}
      </section>
    </>
  );
}
