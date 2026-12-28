import { FormEvent, useCallback, useEffect, useMemo, useState } from "react";
import { ArrowDownLeft, ArrowUpRight, BadgeDollarSign, CalendarClock, Check, FileSpreadsheet, RefreshCw, RotateCcw, ShieldCheck, Wallet, X } from "lucide-react";
import { ApiError, apiRequest, Employee } from "./api";
import { formatCairoDate, getCairoDate } from "./dateUtils";
import { AdvancePlansPanel } from "./finance/AdvancePlansPanel";
import { EmployeeLedgerPanel } from "./finance/EmployeeLedgerPanel";

type TransactionType = "advance" | "withdrawal" | "deduction" | "bonus" | "advanceRepayment" | "adjustment" | "reversal";
type Direction = "addsToEmployeeBalance" | "reducesEmployeeBalance";
type TransactionStatus = "pending" | "approved" | "rejected" | "reversed";
type FinanceTab = "ledger" | "installments" | "statement";

type FinancialTransaction = {
  id: string;
  employeeId: string;
  employeeCode: string;
  employeeName: string;
  type: TransactionType;
  direction: Direction;
  amount: number;
  status: TransactionStatus;
  transactionDateUtc: string;
  description: string;
  recordedByUserId: string;
  approvedByUserId: string | null;
  createdAtUtc: string;
  reversesTransactionId: string | null;
  advancePlanId?: string | null;
  installmentNumber?: number | null;
};

type FinancialSummary = {
  additions: number;
  deductions: number;
  netMovement: number;
  pendingCount: number;
};

const TYPE_OPTIONS: { value: Exclude<TransactionType, "reversal">; label: string }[] = [
  { value: "advance", label: "سُلفة (خصم فوري)" },
  { value: "withdrawal", label: "مسحوب" },
  { value: "deduction", label: "خصم" },
  { value: "bonus", label: "مكافأة" },
  { value: "advanceRepayment", label: "تسوية سُلفة" },
  { value: "adjustment", label: "تسوية يدوية" }
];

const cairoDate = getCairoDate;

function typeLabel(type: TransactionType) {
  const option = TYPE_OPTIONS.find(item => item.value === type);
  if (option) return option.label;
  return "عكس حركة";
}

function statusLabel(status: TransactionStatus) {
  if (status === "pending") return "في انتظار الاعتماد";
  if (status === "approved") return "معتمد";
  if (status === "rejected") return "مرفوض";
  return "معكوس";
}

function money(value: number) {
  return value.toLocaleString("ar-EG", { minimumFractionDigits: 2, maximumFractionDigits: 2 }) + " ج.م";
}

const formatDate = formatCairoDate;

function queryString(values: Record<string, string>) {
  const params = new URLSearchParams();
  Object.entries(values).forEach(([key, value]) => {
    if (value) params.set(key, value);
  });
  const text = params.toString();
  return text ? "?" + text : "";
}

export default function FinancePage({
  token,
  canCreate,
  canReview
}: {
  token: string;
  canCreate: boolean;
  canReview: boolean;
}) {
  const [activeTab, setActiveTab] = useState<FinanceTab>("ledger");
  const [employees, setEmployees] = useState<Employee[]>([]);
  const [transactions, setTransactions] = useState<FinancialTransaction[]>([]);
  const [summary, setSummary] = useState<FinancialSummary>({
    additions: 0, deductions: 0, netMovement: 0, pendingCount: 0
  });
  const [employeeFilter, setEmployeeFilter] = useState("");
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [employeeId, setEmployeeId] = useState("");
  const [type, setType] = useState<Exclude<TransactionType, "reversal">>("advance");
  const [direction, setDirection] = useState<Direction>("addsToEmployeeBalance");
  const [amount, setAmount] = useState("");
  const [transactionDate, setTransactionDate] = useState(cairoDate);
  const [description, setDescription] = useState("");
  const [reversingId, setReversingId] = useState("");
  const [reverseReason, setReverseReason] = useState("");
  const [reversalDate, setReversalDate] = useState(cairoDate);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [reviewingId, setReviewingId] = useState("");
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");

  const load = useCallback(async (preserveNotice = false) => {
    setLoading(true);
    setError("");
    if (!preserveNotice) setNotice("");
    const filters = queryString({ employeeId: employeeFilter, from, to });
    try {
      const [employeeData, transactionData, summaryData] = await Promise.all([
        apiRequest<Employee[]>("/api/employees", token),
        apiRequest<FinancialTransaction[]>("/api/finance/transactions" + filters, token),
        apiRequest<FinancialSummary>("/api/finance/summary" + filters, token)
      ]);
      setEmployees(employeeData);
      setTransactions(transactionData);
      setSummary(summaryData);
      setEmployeeId(current => employeeData.some(item => item.id === current) ? current : (employeeData[0]?.id ?? ""));
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تحميل دفتر الحركات المالية.");
    } finally {
      setLoading(false);
    }
  }, [employeeFilter, from, to, token]);

  useEffect(() => { void load(); }, [load]);

  async function createTransaction(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const value = Number(amount);
    if (!employeeId) {
      setError("اختر العامل أولًا.");
      return;
    }
    if (!Number.isFinite(value) || value <= 0 || value > 100000000) {
      setError("أدخل قيمة صحيحة أكبر من صفر.");
      return;
    }
    if (type === "adjustment" && !direction) {
      setError("حدد اتجاه التسوية اليدوية.");
      return;
    }

    setSaving(true);
    setError("");
    setNotice("");
    try {
      await apiRequest("/api/finance/transactions", token, {
        method: "POST",
        body: JSON.stringify({
          employeeId,
          type,
          amount: value,
          transactionDate,
          description: description.trim(),
          idempotencyKey: crypto.randomUUID(),
          direction: type === "adjustment" ? direction : null
        })
      });
      setAmount("");
      setDescription("");
      await load(true);
      setNotice("تم تسجيل الحركة وإرسالها لاعتماد المدير.");
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تسجيل الحركة المالية.");
    } finally {
      setSaving(false);
    }
  }

  async function review(transactionId: string, decision: "approved" | "rejected") {
    setReviewingId(transactionId);
    setError("");
    setNotice("");
    try {
      await apiRequest("/api/finance/transactions/" + transactionId + "/review", token, {
        method: "POST",
        body: JSON.stringify({ decision, notes: null })
      });
      await load(true);
      setNotice(decision === "approved" ? "تم اعتماد الحركة المالية." : "تم رفض الحركة المالية.");
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذرت مراجعة الحركة المالية.");
    } finally {
      setReviewingId("");
    }
  }

  async function reverse(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!reversingId) return;
    setSaving(true);
    setError("");
    setNotice("");
    try {
      await apiRequest("/api/finance/transactions/" + reversingId + "/reverse", token, {
        method: "POST",
        body: JSON.stringify({
          reason: reverseReason.trim(),
          reversalDate: reversalDate || null
        })
      });
      setReversingId("");
      setReverseReason("");
      await load(true);
      setNotice("تم إنشاء قيد عكسي للحركة المعتمدة.");
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر عكس الحركة.");
    } finally {
      setSaving(false);
    }
  }

  const pendingCount = useMemo(() => transactions.filter(item => item.status === "pending").length, [transactions]);

  return (
    <>
      <div className="finance-ledger-intro">
        <div>
          <p className="eyebrow">الحسابات</p>
          <h2>الشؤون المالية والسُلف</h2>
          <p className="muted">دفتر الحركات المالية، تقسيط السُلف المجدول، وكشف الحساب التفصيلي لكل عامل.</p>
        </div>
        <button type="button" className="secondary-button" onClick={() => void load()} disabled={loading}>
          <RefreshCw size={15} /> تحديث البيانات
        </button>
      </div>

      <div className="page-tabs" role="tablist" aria-label="أقسام الشؤون المالية">
        <button type="button" role="tab" aria-selected={activeTab === "ledger"} className={`tab-button ${activeTab === "ledger" ? "active" : ""}`} onClick={() => setActiveTab("ledger")}>
          <BadgeDollarSign size={15} /> دفتر الحركات المالية
        </button>
        <button type="button" role="tab" aria-selected={activeTab === "installments"} className={`tab-button ${activeTab === "installments" ? "active" : ""}`} onClick={() => setActiveTab("installments")}>
          <CalendarClock size={15} /> تقسيط السُلف
        </button>
        <button type="button" role="tab" aria-selected={activeTab === "statement"} className={`tab-button ${activeTab === "statement" ? "active" : ""}`} onClick={() => setActiveTab("statement")}>
          <FileSpreadsheet size={15} /> كشف حساب عامل
        </button>
      </div>

      {activeTab === "installments" ? (
        <AdvancePlansPanel token={token} employees={employees} canCreate={canCreate} canReview={canReview} />
      ) : activeTab === "statement" ? (
        <EmployeeLedgerPanel token={token} employees={employees} />
      ) : (
        <>
          <div className="finance-ledger-summary">
            <article><span className="finance-ledger-icon add"><ArrowUpRight size={18} /></span><div><small>إجمالي الإضافات المعتمدة</small><strong>{money(summary.additions)}</strong></div></article>
            <article><span className="finance-ledger-icon subtract"><ArrowDownLeft size={18} /></span><div><small>إجمالي الخصومات المعتمدة</small><strong>{money(summary.deductions)}</strong></div></article>
            <article><span className="finance-ledger-icon net"><Wallet size={18} /></span><div><small>صافي حركة الحساب</small><strong>{money(summary.netMovement)}</strong></div></article>
            <article><span className="finance-ledger-icon pending"><ShieldCheck size={18} /></span><div><small>حركات معلّقة</small><strong>{summary.pendingCount.toLocaleString("ar-EG")}</strong></div></article>
          </div>

          {error && <div className="inline-error" role="alert">{error}</div>}
          {notice && <div className="inline-success" role="status">{notice}</div>}

          {canCreate && (
            <section className="panel finance-create-panel">
              <div className="schedule-panel-heading">
                <div><h3>تسجيل حركة مالية</h3><p>الحركة لا تؤثر على إجمالي الحساب إلا بعد اعتماد المدير. لتقسيط سُلفة كبيرة استخدم تبويب «تقسيط السُلف».</p></div>
              </div>
              <form className="finance-create-form" onSubmit={createTransaction}>
                <div className="form-field"><label>العامل *</label><select value={employeeId} onChange={event => setEmployeeId(event.target.value)} required disabled={employees.length === 0}>
                  {employees.length === 0 && <option value="">لا يوجد عامل مسجل</option>}
                  {employees.map(employee => <option key={employee.id} value={employee.id}>{employee.fullName} — {employee.employeeCode}</option>)}
                </select></div>
                <div className="form-field"><label>نوع الحركة *</label><select value={type} onChange={event => setType(event.target.value as typeof type)}>
                  {TYPE_OPTIONS.map(option => <option key={option.value} value={option.value}>{option.label}</option>)}
                </select></div>
                <div className="form-field"><label>القيمة بالجنيه *</label><input type="number" min="0.01" max="100000000" step="0.01" value={amount} onChange={event => setAmount(event.target.value)} required placeholder="0.00" /></div>
                <div className="form-field"><label>تاريخ الحركة *</label><input type="date" value={transactionDate} onChange={event => setTransactionDate(event.target.value)} required /></div>
                {type === "adjustment" && <div className="form-field"><label>اتجاه التسوية *</label><select value={direction} onChange={event => setDirection(event.target.value as Direction)}>
                  <option value="addsToEmployeeBalance">إضافة لمستحق العامل</option>
                  <option value="reducesEmployeeBalance">خصم من مستحق العامل</option>
                </select></div>}
                <div className="form-field finance-description-field"><label>البيان / السبب *</label><input value={description} onChange={event => setDescription(event.target.value)} maxLength={1000} required placeholder="اكتب سبب الحركة أو رقم المستند..." /></div>
                <div className="finance-submit-row"><span>السُلف والمسحوبات والخصومات تقلل المستحق، والمكافآت تزيده.</span><button type="submit" className="primary-button" disabled={saving || employees.length === 0}>{saving ? "جارٍ الحفظ..." : "تسجيل الحركة"}</button></div>
              </form>
            </section>
          )}

          <section className="panel finance-ledger-panel">
            <div className="finance-ledger-toolbar">
              <div><h3>سجل الحركات</h3><p>{transactions.length.toLocaleString("ar-EG")} حركة · {pendingCount.toLocaleString("ar-EG")} معلّقة ضمن النتائج</p></div>
              <div className="finance-filters">
                <select aria-label="تصفية حسب العامل" value={employeeFilter} onChange={event => setEmployeeFilter(event.target.value)}>
                  <option value="">كل العاملين</option>
                  {employees.map(employee => <option key={employee.id} value={employee.id}>{employee.fullName}</option>)}
                </select>
                <label>من <input type="date" value={from} onChange={event => setFrom(event.target.value)} /></label>
                <label>إلى <input type="date" value={to} min={from || undefined} onChange={event => setTo(event.target.value)} /></label>
              </div>
            </div>

            {loading ? <div className="table-message">جارٍ تحميل دفتر الحركات...</div> : transactions.length === 0 ? (
              <div className="schedule-empty"><BadgeDollarSign size={24} /><strong>لا توجد حركات مالية في هذه الفترة</strong><p>سجّل أول حركة للعاملين وستظهر هنا.</p></div>
            ) : (
              <div className="table-wrap">
                <table className="leave-table finance-ledger-table">
                  <thead><tr><th>العامل</th><th>النوع</th><th>التاريخ</th><th>القيمة</th><th>الاتجاه</th><th>البيان</th><th>الحالة</th>{canReview && <th>الإجراء</th>}</tr></thead>
                  <tbody>{transactions.map(item => (
                    <tr key={item.id}>
                      <td><div className="leave-employee"><strong>{item.employeeName}</strong><small>{item.employeeCode}</small></div></td>
                      <td>
                        {typeLabel(item.type)}
                        {item.installmentNumber ? <span className="cycle-badge" style={{ marginRight: 6 }}>قسط #{item.installmentNumber}</span> : null}
                      </td>
                      <td>{formatDate(item.transactionDateUtc)}</td>
                      <td className="finance-amount">{money(item.amount)}</td>
                      <td><span className={"finance-direction " + (item.direction === "addsToEmployeeBalance" ? "add" : "subtract")}>{item.direction === "addsToEmployeeBalance" ? "إضافة" : "خصم"}</span></td>
                      <td className="finance-description-cell">{item.description}</td>
                      <td><span className={"leave-status " + (item.status === "reversed" ? "cancelled" : item.status)}>{statusLabel(item.status)}</span></td>
                      {canReview && <td className="finance-action-cell">
                        {item.status === "pending" ? <div className="leave-review-actions">
                          <button type="button" className="leave-approve" disabled={reviewingId === item.id} onClick={() => void review(item.id, "approved")}><Check size={14} /> اعتماد</button>
                          <button type="button" className="leave-reject" disabled={reviewingId === item.id} onClick={() => void review(item.id, "rejected")}><X size={14} /> رفض</button>
                        </div> : item.status === "approved" && item.type !== "reversal" ? (
                          <button type="button" className="finance-reverse-button" onClick={() => { setReversingId(item.id); setReverseReason(""); setReversalDate(cairoDate()); }}><RotateCcw size={14} /> عكس الحركة</button>
                        ) : <span className="muted-action">—</span>}
                      </td>}
                    </tr>
                  ))}</tbody>
                </table>
              </div>
            )}
          </section>
        </>
      )}

      {reversingId && (
        <div className="modal-backdrop" role="presentation">
          <section className="employee-modal finance-reversal-modal" role="dialog" aria-modal="true" aria-labelledby="finance-reversal-title">
            <div className="modal-heading"><div><p className="eyebrow">مراجعة مالية</p><h2 id="finance-reversal-title">عكس حركة معتمدة</h2></div>
              <button type="button" className="icon-button" onClick={() => setReversingId("")} aria-label="إغلاق"><X size={18} /></button>
            </div>
            <form className="employee-form" onSubmit={reverse}>
              <div className="form-field">
                <label htmlFor="reversal-date">تاريخ القيد العكسي *</label>
                <input id="reversal-date" type="date" value={reversalDate} onChange={event => setReversalDate(event.target.value)} required />
              </div>
              <div className="form-field"><label>سبب العكس *</label><input value={reverseReason} onChange={event => setReverseReason(event.target.value)} maxLength={1000} required placeholder="سبب واضح للعكس ورقم المستند إن وجد..." /></div>
              <p className="finance-reversal-warning">سيتم تسجيل حركة عكسية جديدة في التاريخ المحدد (ضمن فترة مفتوحة) والاحتفاظ بالحركة الأصلية وسجل المراجعة.</p>
              <div className="modal-actions">
                <button type="button" className="secondary-button" onClick={() => setReversingId("")} disabled={saving}>إلغاء</button>
                <button type="submit" className="primary-button" disabled={saving}>{saving ? "جارٍ التنفيذ..." : "تأكيد عكس الحركة"}</button>
              </div>
            </form>
          </section>
        </div>
      )}
    </>
  );
}
