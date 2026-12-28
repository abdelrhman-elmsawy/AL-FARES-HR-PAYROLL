import { useCallback, useEffect, useState } from "react";
import { Download, FileSpreadsheet, RefreshCw, Wallet } from "lucide-react";
import { ApiError, apiRequest, Employee, PayCycle } from "../api";
import { formatCairoDate } from "../dateUtils";
import { PAY_CYCLE_LABELS, PayrollStatus, STATUS_LABELS } from "../payroll/types";

type LedgerTransaction = {
  id: string;
  type: string;
  direction: "addsToEmployeeBalance" | "reducesEmployeeBalance";
  amount: number;
  status: string;
  transactionDateUtc: string;
  description: string;
  installmentNumber: number | null;
};

type LedgerPayrollEntry = {
  payrollItemId: string;
  payrollPeriodId: string;
  startsOn: string;
  endsOn: string;
  payCycle: PayCycle;
  status: PayrollStatus;
  grossEarnings: number;
  totalDeductions: number;
  netPayable: number;
  paidAmount: number;
  balanceDue: number;
};

type EmployeeLedger = {
  employeeId: string;
  employeeCode: string;
  employeeName: string;
  status: string;
  totalAdditions: number;
  totalDeductions: number;
  netFinancialMovement: number;
  totalApprovedPayrollNet: number;
  totalPayrollPaid: number;
  totalPayrollBalanceDue: number;
  transactions: LedgerTransaction[];
  payrollPeriods: LedgerPayrollEntry[];
};

function money(value: number) {
  return value.toLocaleString("ar-EG", { minimumFractionDigits: 2, maximumFractionDigits: 2 }) + " ج.م";
}

function csvCell(value: unknown) {
  const text = value === null || value === undefined ? "" : String(value);
  return '"' + text.replace(/"/g, '""') + '"';
}

export function EmployeeLedgerPanel({ token, employees }: { token: string; employees: Employee[] }) {
  const [selectedEmployeeId, setSelectedEmployeeId] = useState(employees[0]?.id ?? "");
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [ledger, setLedger] = useState<EmployeeLedger | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState("");

  useEffect(() => {
    if (!selectedEmployeeId && employees.length > 0) setSelectedEmployeeId(employees[0].id);
  }, [employees, selectedEmployeeId]);

  const load = useCallback(async () => {
    if (!selectedEmployeeId) return;
    setLoading(true);
    setError("");
    const params = new URLSearchParams();
    if (from) params.set("from", from);
    if (to) params.set("to", to);
    const qs = params.toString() ? "?" + params.toString() : "";
    try {
      const data = await apiRequest<EmployeeLedger>(`/api/finance/employees/${selectedEmployeeId}/ledger${qs}`, token);
      setLedger(data);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تحميل كشف حساب العامل.");
    } finally {
      setLoading(false);
    }
  }, [selectedEmployeeId, from, to, token]);

  useEffect(() => { void load(); }, [load]);

  function exportCsv() {
    if (!ledger) return;
    const headers = ["التاريخ", "النوع", "الاتجاه", "القيمة", "الحالة", "البيان"];
    const rows = ledger.transactions.map((tx) => [
      formatCairoDate(tx.transactionDateUtc),
      tx.type,
      tx.direction === "addsToEmployeeBalance" ? "إضافة" : "خصم",
      tx.amount,
      tx.status,
      tx.description
    ]);
    const csv = "\uFEFF" + [headers, ...rows].map(r => r.map(csvCell).join(",")).join("\r\n");
    const blob = new Blob([csv], { type: "text/csv;charset=utf-8;" });
    const url = URL.createObjectURL(blob);
    const a = document.createElement("a");
    a.href = url;
    a.download = `ledger-${ledger.employeeCode}.csv`;
    document.body.appendChild(a);
    a.click();
    a.remove();
    URL.revokeObjectURL(url);
  }

  return (
    <>
      <section className="panel finance-create-panel">
        <div className="finance-ledger-toolbar">
          <div>
            <h3>كشف حساب مالي تفصيلي للعامل</h3>
            <p>ملخص شامل لكل السُلف والخصومات والمكافآت والرواتب والمدفوعات والمتبقي.</p>
          </div>
          <div className="finance-filters">
            <select aria-label="اختر العامل" value={selectedEmployeeId} onChange={e => setSelectedEmployeeId(e.target.value)}>
              {employees.map(emp => <option key={emp.id} value={emp.id}>{emp.fullName} — {emp.employeeCode}</option>)}
            </select>
            <label>من <input type="date" value={from} onChange={e => setFrom(e.target.value)} /></label>
            <label>إلى <input type="date" value={to} min={from || undefined} onChange={e => setTo(e.target.value)} /></label>
            <button type="button" className="secondary-button" onClick={() => void load()} disabled={loading}><RefreshCw size={14} /> تحديث</button>
            <button type="button" className="secondary-button" onClick={exportCsv} disabled={!ledger || ledger.transactions.length === 0}><Download size={14} /> CSV</button>
          </div>
        </div>
      </section>

      {error && <div className="inline-error" role="alert">{error}</div>}
      {loading && <div className="table-message">جارٍ تحميل كشف الحساب...</div>}

      {ledger && !loading && (
        <>
          <div className="finance-ledger-summary">
            <article><span className="finance-ledger-icon add"><Wallet size={18} /></span><div><small>صافي الرواتب المعتمدة</small><strong>{money(ledger.totalApprovedPayrollNet)}</strong></div></article>
            <article><span className="finance-ledger-icon net"><FileSpreadsheet size={18} /></span><div><small>إجمالي المدفوع للعامل</small><strong>{money(ledger.totalPayrollPaid)}</strong></div></article>
            <article><span className="finance-ledger-icon pending"><Wallet size={18} /></span><div><small>المتبقي للصرف</small><strong>{money(ledger.totalPayrollBalanceDue)}</strong></div></article>
            <article><span className="finance-ledger-icon subtract"><Wallet size={18} /></span><div><small>صافي الحركات المالية</small><strong>{money(ledger.netFinancialMovement)}</strong></div></article>
          </div>

          <section className="panel finance-ledger-panel">
            <div className="finance-ledger-toolbar">
              <div><h3>سجل دورات الرواتب ({ledger.payrollPeriods.length})</h3></div>
            </div>
            {ledger.payrollPeriods.length === 0 ? (
              <div className="table-message">لا توجد دورات رواتب مسجلة لهذا العامل في النطاق المحدد.</div>
            ) : (
              <div className="table-wrap">
                <table className="leave-table">
                  <thead><tr><th>الفترة</th><th>الدورة</th><th>الحالة</th><th>الإجمالي</th><th>الخصومات</th><th>الصافي</th><th>المدفوع</th><th>المتبقي</th></tr></thead>
                  <tbody>
                    {ledger.payrollPeriods.map(row => (
                      <tr key={row.payrollItemId}>
                        <td>{row.startsOn} – {row.endsOn}</td>
                        <td><span className="cycle-badge">{PAY_CYCLE_LABELS[row.payCycle ?? "all"]}</span></td>
                        <td><span className={"leave-status payroll-status " + row.status}>{STATUS_LABELS[row.status]}</span></td>
                        <td>{money(row.grossEarnings)}</td>
                        <td>{money(row.totalDeductions)}</td>
                        <td className="finance-amount">{money(row.netPayable)}</td>
                        <td>{money(row.paidAmount)}</td>
                        <td className={row.balanceDue > 0 ? "payroll-balance-due" : "payroll-balance-settled"}>{money(row.balanceDue)}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </section>

          <section className="panel finance-ledger-panel" style={{ marginTop: 14 }}>
            <div className="finance-ledger-toolbar">
              <div><h3>سجل الحركات المالية ({ledger.transactions.length})</h3></div>
            </div>
            {ledger.transactions.length === 0 ? (
              <div className="table-message">لا توجد حركات مالية لهذا العامل في النطاق المحدد.</div>
            ) : (
              <div className="table-wrap">
                <table className="leave-table">
                  <thead><tr><th>التاريخ</th><th>النوع</th><th>القيمة</th><th>الاتجاه</th><th>الحالة</th><th>البيان</th></tr></thead>
                  <tbody>
                    {ledger.transactions.map(tx => (
                      <tr key={tx.id}>
                        <td>{formatCairoDate(tx.transactionDateUtc)}</td>
                        <td>{tx.type}{tx.installmentNumber ? ` (#${tx.installmentNumber})` : ""}</td>
                        <td className="finance-amount">{money(tx.amount)}</td>
                        <td><span className={"finance-direction " + (tx.direction === "addsToEmployeeBalance" ? "add" : "subtract")}>{tx.direction === "addsToEmployeeBalance" ? "إضافة" : "خصم"}</span></td>
                        <td>{tx.status}</td>
                        <td>{tx.description}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </section>
        </>
      )}
    </>
  );
}
