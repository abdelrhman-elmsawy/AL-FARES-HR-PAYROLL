import { FormEvent, useCallback, useEffect, useState } from "react";
import { Check, ChevronDown, CircleDollarSign, ClipboardList, CreditCard, FileText, RefreshCw, Wallet, X } from "lucide-react";
import { ApiError, apiRequest } from "./api";

type PayrollStatus = "draft" | "calculated" | "reviewed" | "approved" | "partiallyPaid" | "paid" | "cancelled";
type PayrollLineType =
  | "baseWage" | "overtime" | "bonus" | "lateDeduction" | "absenceDeduction"
  | "permissionDeduction" | "advanceSettlement" | "withdrawal" | "otherDeduction" | "adjustment";
type Direction = "addsToEmployeeBalance" | "reducesEmployeeBalance";
type PaymentMethod = "cash" | "bankTransfer" | "mobileWallet" | "cheque" | "other";

type PayrollPeriod = {
  id: string;
  startsOn: string;
  endsOn: string;
  status: PayrollStatus;
  employeeCount: number;
  grossEarnings: number;
  totalDeductions: number;
  netPayable: number;
  paidAmount: number;
  createdAtUtc: string;
  approvedAtUtc: string | null;
};

type PayrollLine = {
  id: string;
  type: PayrollLineType;
  direction: Direction;
  amount: number;
  description: string;
  sourceReference: string | null;
};

type PayrollPayment = {
  id: string;
  amount: number;
  paidAtUtc: string;
  paymentMethod: string;
  referenceNumber: string | null;
};

type PayrollItem = {
  id: string;
  employeeId: string;
  employeeCode: string;
  employeeName: string;
  grossEarnings: number;
  totalDeductions: number;
  netPayable: number;
  paidAmount: number;
  balanceDue: number;
  policySnapshotJson: string;
  lines: PayrollLine[];
  payments: PayrollPayment[];
};

type PayrollPeriodDetails = {
  id: string;
  startsOn: string;
  endsOn: string;
  status: PayrollStatus;
  createdByUserId: string;
  createdAtUtc: string;
  approvedByManagerUserId: string | null;
  approvedAtUtc: string | null;
  items: PayrollItem[];
};

const STATUS_LABELS: Record<PayrollStatus, string> = {
  draft: "مسودة",
  calculated: "تم الحساب",
  reviewed: "تمت المراجعة",
  approved: "معتمدة",
  partiallyPaid: "مدفوعة جزئيًا",
  paid: "مدفوعة",
  cancelled: "ملغاة"
};

const LINE_LABELS: Record<PayrollLineType, string> = {
  baseWage: "الأجر الأساسي",
  overtime: "عمل إضافي",
  bonus: "مكافأة",
  lateDeduction: "خصم تأخير",
  absenceDeduction: "خصم غياب",
  permissionDeduction: "خصم استئذان / راحة",
  advanceSettlement: "تسوية سُلفة",
  withdrawal: "مسحوبات",
  otherDeduction: "خصم آخر",
  adjustment: "تسوية"
};

const PAYMENT_METHODS: { value: PaymentMethod; label: string }[] = [
  { value: "cash", label: "نقدي" },
  { value: "bankTransfer", label: "تحويل بنكي" },
  { value: "mobileWallet", label: "محفظة إلكترونية" },
  { value: "cheque", label: "شيك" },
  { value: "other", label: "أخرى" }
];

function cairoDate() {
  const parts = new Intl.DateTimeFormat("en-CA", {
    timeZone: "Africa/Cairo", year: "numeric", month: "2-digit", day: "2-digit"
  }).formatToParts(new Date());
  const values = Object.fromEntries(parts.map(part => [part.type, part.value]));
  return values.year + "-" + values.month + "-" + values.day;
}

function money(value: number) {
  return value.toLocaleString("ar-EG", {
    minimumFractionDigits: 2, maximumFractionDigits: 2
  }) + " ج.م";
}

function formatDate(value: string) {
  const [year, month, day] = value.slice(0, 10).split("-").map(Number);
  return new Intl.DateTimeFormat("ar-EG", {
    year: "numeric", month: "short", day: "numeric"
  }).format(new Date(year, month - 1, day));
}

function formatDateTime(value: string) {
  return new Intl.DateTimeFormat("ar-EG", {
    timeZone: "Africa/Cairo", dateStyle: "medium", timeStyle: "short"
  }).format(new Date(value));
}

function methodLabel(value: string) {
  const normalized = value.trim().toLowerCase();
  const labels: Record<string, string> = {
    cash: "نقدي",
    "bank transfer": "تحويل بنكي",
    banktransfer: "تحويل بنكي",
    "mobile wallet": "محفظة إلكترونية",
    mobilewallet: "محفظة إلكترونية",
    cheque: "شيك",
    other: "أخرى"
  };
  return labels[normalized]
    ?? PAYMENT_METHODS.find(method => method.value === value)?.label
    ?? value;
}

export default function PayrollPage({
  token,
  canCreatePeriod,
  canCalculate,
  canApprove,
  canRecordPayments
}: {
  token: string;
  canCreatePeriod: boolean;
  canCalculate: boolean;
  canApprove: boolean;
  canRecordPayments: boolean;
}) {
  const today = cairoDate();
  const [periodStart, setPeriodStart] = useState(today.slice(0, 7) + "-01");
  const [periodEnd, setPeriodEnd] = useState(today);
  const [periods, setPeriods] = useState<PayrollPeriod[]>([]);
  const [selectedPeriodId, setSelectedPeriodId] = useState("");
  const [details, setDetails] = useState<PayrollPeriodDetails | null>(null);
  const [loading, setLoading] = useState(true);
  const [detailsLoading, setDetailsLoading] = useState(false);
  const [saving, setSaving] = useState(false);
  const [busyAction, setBusyAction] = useState("");
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const [paymentItem, setPaymentItem] = useState<PayrollItem | null>(null);
  const [payslipItem, setPayslipItem] = useState<PayrollItem | null>(null);
  const [paymentAmount, setPaymentAmount] = useState("");
  const [paymentMethod, setPaymentMethod] = useState<PaymentMethod>("cash");
  const [paymentReference, setPaymentReference] = useState("");

  const loadPeriods = useCallback(async () => {
    setLoading(true);
    setError("");
    try {
      const data = await apiRequest<PayrollPeriod[]>("/api/payroll/periods", token);
      setPeriods(data);
      setSelectedPeriodId(current =>
        current && data.some(period => period.id === current)
          ? current
          : (data[0]?.id ?? "")
      );
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تحميل فترات الرواتب.");
    } finally {
      setLoading(false);
    }
  }, [token]);

  const loadDetails = useCallback(async (periodId: string, preserveNotice = false) => {
    if (!periodId) {
      setDetails(null);
      return;
    }
    setDetailsLoading(true);
    setError("");
    if (!preserveNotice) setNotice("");
    try {
      const data = await apiRequest<PayrollPeriodDetails>(
        "/api/payroll/periods/" + periodId, token
      );
      setDetails(data);
    } catch (err) {
      setDetails(null);
      setError(err instanceof ApiError ? err.message : "تعذر تحميل كشف الرواتب.");
    } finally {
      setDetailsLoading(false);
    }
  }, [token]);

  useEffect(() => { void loadPeriods(); }, [loadPeriods]);
  useEffect(() => { void loadDetails(selectedPeriodId); }, [selectedPeriodId, loadDetails]);
  useEffect(() => { setPayslipItem(null); }, [selectedPeriodId]);
  useEffect(() => {
    if (payslipItem) document.body.classList.add("payslip-print-mode");
    else document.body.classList.remove("payslip-print-mode");
    return () => document.body.classList.remove("payslip-print-mode");
  }, [payslipItem]);

  async function createPeriod(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!periodStart || !periodEnd || periodEnd < periodStart) {
      setError("راجع تاريخ بداية ونهاية فترة الرواتب.");
      return;
    }
    setSaving(true);
    setError("");
    setNotice("");
    try {
      const result = await apiRequest<{ id: string }>("/api/payroll/periods", token, {
        method: "POST",
        body: JSON.stringify({ startsOn: periodStart, endsOn: periodEnd })
      });
      await loadPeriods();
      setSelectedPeriodId(result.id);
      setNotice("تم إنشاء فترة الرواتب كمسودة. احسبها بعد مراجعة الحضور والسياسات.");
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر إنشاء فترة الرواتب.");
    } finally {
      setSaving(false);
    }
  }

  async function runPeriodAction(action: "calculate" | "approve") {
    if (!details) return;
    setBusyAction(action);
    setError("");
    setNotice("");
    try {
      await apiRequest(
        "/api/payroll/periods/" + details.id + "/" + action,
        token,
        { method: "POST" }
      );
      await Promise.all([
        loadPeriods(),
        loadDetails(details.id, true)
      ]);
      setNotice(action === "calculate"
        ? "تم حساب كشف الرواتب وحفظ تفاصيل البنود."
        : "تم اعتماد فترة الرواتب، ويمكن الآن تسجيل الدفعات.");
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تنفيذ الإجراء على فترة الرواتب.");
    } finally {
      setBusyAction("");
    }
  }

  function openPayment(item: PayrollItem) {
    setPaymentItem(item);
    setPaymentAmount(item.balanceDue.toFixed(2));
    setPaymentMethod("cash");
    setPaymentReference("");
    setError("");
    setNotice("");
  }

  async function recordPayment(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!details || !paymentItem) return;
    const amount = Number(paymentAmount);
    if (!Number.isFinite(amount) || amount <= 0 || amount > paymentItem.balanceDue) {
      setError("قيمة الدفعة يجب أن تكون أكبر من صفر ولا تتجاوز الرصيد المتبقي.");
      return;
    }

    setSaving(true);
    setError("");
    setNotice("");
    try {
      await apiRequest(
        "/api/payroll/periods/" + details.id + "/items/" + paymentItem.id + "/payments",
        token,
        {
          method: "POST",
          body: JSON.stringify({
            amount,
            paymentMethod,
            referenceNumber: paymentReference.trim() || null
          })
        }
      );
      setPaymentItem(null);
      await Promise.all([loadPeriods(), loadDetails(details.id, true)]);
      setNotice("تم تسجيل الدفعة وتحديث الرصيد المتبقي للعامل.");
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تسجيل الدفعة.");
    } finally {
      setSaving(false);
    }
  }

  const totals = details?.items.reduce((result, item) => ({
    gross: result.gross + item.grossEarnings,
    deductions: result.deductions + item.totalDeductions,
    net: result.net + item.netPayable,
    paid: result.paid + item.paidAmount,
    due: result.due + Math.max(item.balanceDue, 0)
  }), { gross: 0, deductions: 0, net: 0, paid: 0, due: 0 }) ?? {
    gross: 0, deductions: 0, net: 0, paid: 0, due: 0
  };

  return (
    <>
      <div className="payroll-intro">
        <div>
          <p className="eyebrow">الحسابات</p>
          <h2>إدارة المرتبات</h2>
          <p className="muted">إنشاء فترات الرواتب وحساب المستحقات واعتمادها وتسجيل المدفوعات الجزئية.</p>
        </div>
        <button type="button" className="secondary-button" onClick={() => {
          void loadPeriods();
          if (selectedPeriodId) void loadDetails(selectedPeriodId, true);
        }} disabled={loading || detailsLoading}>
          <RefreshCw size={15} /> تحديث البيانات
        </button>
      </div>

      {error && <div className="inline-error" role="alert">{error}</div>}
      {notice && <div className="inline-success" role="status">{notice}</div>}

      {canCreatePeriod && (
        <section className="panel payroll-create-panel">
          <div className="schedule-panel-heading">
            <div><h3>إنشاء فترة رواتب</h3><p>لا يمكن إنشاء فترة تتداخل مع فترة أخرى غير ملغاة.</p></div>
          </div>
          <form className="payroll-create-form" onSubmit={createPeriod}>
            <div className="form-field">
              <label htmlFor="payroll-start">من تاريخ *</label>
              <input id="payroll-start" type="date" value={periodStart}
                onChange={event => setPeriodStart(event.target.value)} required />
            </div>
            <div className="form-field">
              <label htmlFor="payroll-end">إلى تاريخ *</label>
              <input id="payroll-end" type="date" min={periodStart || undefined}
                value={periodEnd} onChange={event => setPeriodEnd(event.target.value)} required />
            </div>
            <button type="submit" className="primary-button" disabled={saving}>
              {saving ? "جارٍ الإنشاء..." : "إنشاء فترة الرواتب"}
            </button>
          </form>
        </section>
      )}

      <section className="panel payroll-periods-panel">
        <div className="finance-ledger-toolbar">
          <div><h3>فترات الرواتب</h3><p>{periods.length.toLocaleString("ar-EG")} فترة مسجلة</p></div>
        </div>
        {loading ? <div className="table-message">جارٍ تحميل فترات الرواتب...</div> : periods.length === 0 ? (
          <div className="schedule-empty">
            <ClipboardList size={24} />
            <strong>لا توجد فترات رواتب حتى الآن</strong>
            <p>أنشئ فترة رواتب جديدة لبدء إعداد الكشوف.</p>
          </div>
        ) : (
          <div className="table-wrap">
            <table className="leave-table payroll-period-table">
              <thead><tr><th>الفترة</th><th>عدد العاملين</th><th>إجمالي المستحقات</th><th>المدفوع</th><th>الحالة</th><th>عرض</th></tr></thead>
              <tbody>
                {periods.map(period => (
                  <tr key={period.id} className={selectedPeriodId === period.id ? "payroll-selected-row" : ""}>
                    <td><strong>{formatDate(period.startsOn)} – {formatDate(period.endsOn)}</strong></td>
                    <td>{period.employeeCount.toLocaleString("ar-EG")}</td>
                    <td className="finance-amount">{money(period.netPayable)}</td>
                    <td className="finance-amount">{money(period.paidAmount)}</td>
                    <td><span className={"leave-status payroll-status " + period.status}>{STATUS_LABELS[period.status]}</span></td>
                    <td><button type="button" className="payroll-select-button"
                      onClick={() => setSelectedPeriodId(period.id)}
                      aria-pressed={selectedPeriodId === period.id}>
                      {selectedPeriodId === period.id ? "محدد" : "عرض الكشف"}
                    </button></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>

      {details && (
        <>
          <div className="payroll-details-heading">
            <div>
              <p className="eyebrow">كشف الفترة</p>
              <h3>{formatDate(details.startsOn)} – {formatDate(details.endsOn)}</h3>
              <span className={"leave-status payroll-status " + details.status}>{STATUS_LABELS[details.status]}</span>
            </div>
            <div className="payroll-period-actions">
              {details.status === "draft" && canCalculate && (
                <button type="button" className="primary-button" disabled={!!busyAction}
                  onClick={() => void runPeriodAction("calculate")}>
                  <FileText size={15} /> {busyAction === "calculate" ? "جارٍ الحساب..." : "حساب الرواتب"}
                </button>
              )}
              {details.status === "calculated" && canApprove && (
                <button type="button" className="primary-button" disabled={!!busyAction}
                  onClick={() => void runPeriodAction("approve")}>
                  <Check size={15} /> {busyAction === "approve" ? "جارٍ الاعتماد..." : "اعتماد الفترة"}
                </button>
              )}
              {(details.status === "approved" || details.status === "partiallyPaid") && (
                <span className="payroll-payment-enabled"><CreditCard size={15} /> متاح تسجيل الدفعات</span>
              )}
            </div>
          </div>

          <div className="finance-ledger-summary payroll-summary">
            <article><span className="finance-ledger-icon add"><Wallet size={18} /></span><div><small>إجمالي الأجور والإضافات</small><strong>{money(totals.gross)}</strong></div></article>
            <article><span className="finance-ledger-icon subtract"><CircleDollarSign size={18} /></span><div><small>إجمالي الخصومات</small><strong>{money(totals.deductions)}</strong></div></article>
            <article><span className="finance-ledger-icon net"><ClipboardList size={18} /></span><div><small>صافي المستحقات</small><strong>{money(totals.net)}</strong></div></article>
            <article><span className="finance-ledger-icon pending"><CreditCard size={18} /></span><div><small>المتبقي للصرف</small><strong>{money(totals.due)}</strong></div></article>
          </div>

          <section className="panel payroll-items-panel">
            <div className="finance-ledger-toolbar">
              <div><h3>كشف مستحقات العاملين</h3><p>{details.items.length.toLocaleString("ar-EG")} عامل · المدفوع {money(totals.paid)}</p></div>
            </div>
            {detailsLoading ? <div className="table-message">جارٍ تحميل تفاصيل الكشف...</div> : details.items.length === 0 ? (
              <div className="schedule-empty"><ClipboardList size={24} /><strong>لا توجد بنود رواتب لهذه الفترة</strong></div>
            ) : (
              <div className="table-wrap">
                <table className="leave-table payroll-items-table">
                  <thead><tr><th>العامل</th><th>إجمالي الأجر</th><th>الخصومات</th><th>الصافي</th><th>المدفوع</th><th>المتبقي</th><th>إجراء</th></tr></thead>
                  <tbody>
                    {details.items.map(item => (
                      <tr key={item.id}>
                        <td><div className="leave-employee"><strong>{item.employeeName}</strong><small>{item.employeeCode}</small></div></td>
                        <td>{money(item.grossEarnings)}</td>
                        <td>{money(item.totalDeductions)}</td>
                        <td className="finance-amount">{money(item.netPayable)}</td>
                        <td>{money(item.paidAmount)}</td>
                        <td className={item.balanceDue > 0 ? "payroll-balance-due" : "payroll-balance-settled"}>{money(item.balanceDue)}</td>
                        <td>
                          <div className="payroll-row-actions">
                            {details.status !== "draft" && details.status !== "cancelled" && (
                              <button type="button" className="payroll-payslip-button"
                                onClick={() => setPayslipItem(item)}
                                aria-label={"عرض قسيمة راتب " + item.employeeName}>
                                <FileText size={14} /> قسيمة الراتب
                              </button>
                            )}
                            {canRecordPayments
                              && (details.status === "approved" || details.status === "partiallyPaid")
                              && item.balanceDue > 0 && (
                                <button type="button" className="payroll-pay-button" onClick={() => openPayment(item)}>
                                  <CreditCard size={14} /> تسجيل دفعة
                                </button>
                              )}
                          </div>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </section>

          <section className="panel payroll-detail-breakdown">
            <div className="finance-ledger-toolbar"><div><h3>تفاصيل البنود وسجل الصرف</h3><p>افتح العامل لعرض طريقة حساب المستحقات والدفعات المسجلة.</p></div></div>
            <div className="payroll-breakdown-list">
              {details.items.map(item => (
                <details className="payroll-breakdown-item" key={item.id}>
                  <summary>
                    <span><strong>{item.employeeName}</strong><small>{item.employeeCode}</small></span>
                    <span>{money(item.netPayable)} <ChevronDown size={15} /></span>
                  </summary>
                  <div className="payroll-breakdown-content">
                    <div>
                      <h4>بنود الحساب</h4>
                      {item.lines.length === 0 ? <p className="muted">لا توجد بنود تفصيلية.</p> : (
                        <ul className="payroll-line-list">
                          {item.lines.map(line => (
                            <li key={line.id}>
                              <span><strong>{LINE_LABELS[line.type]}</strong><small>{line.description}</small></span>
                              <b className={line.direction === "addsToEmployeeBalance" ? "payroll-line-add" : "payroll-line-subtract"}>
                                {line.direction === "reducesEmployeeBalance" ? "− " : "+ "}{money(line.amount)}
                              </b>
                            </li>
                          ))}
                        </ul>
                      )}
                    </div>
                    <div>
                      <h4>سجل الدفعات</h4>
                      {item.payments.length === 0 ? <p className="muted">لم يتم تسجيل دفعات لهذا العامل بعد.</p> : (
                        <ul className="payroll-line-list payroll-payment-list">
                          {item.payments.map(payment => (
                            <li key={payment.id}>
                              <span><strong>{methodLabel(payment.paymentMethod)}</strong><small>{formatDateTime(payment.paidAtUtc)}{payment.referenceNumber ? " · مرجع " + payment.referenceNumber : ""}</small></span>
                              <b>{money(payment.amount)}</b>
                            </li>
                          ))}
                        </ul>
                      )}
                    </div>
                  </div>
                </details>
              ))}
            </div>
          </section>
        </>
      )}

      {!details && !detailsLoading && selectedPeriodId && (
        <div className="table-message">تعذر تحميل كشف الفترة المحددة.</div>
      )}

      {payslipItem && details && (
        <div className="payslip-preview-backdrop" role="presentation">
          <div className="payslip-preview-toolbar">
            <p>معاينة قسيمة الراتب · من نافذة الطباعة اختر «حفظ كملف PDF» للتصدير.</p>
            <div>
              <button type="button" className="primary-button" onClick={() => window.print()}>
                <FileText size={15} /> طباعة / حفظ PDF
              </button>
              <button type="button" className="secondary-button" onClick={() => setPayslipItem(null)}>
                <X size={15} /> إغلاق
              </button>
            </div>
          </div>
          <article className="payslip-print-document" dir="rtl">
            <header className="payslip-print-header">
              <div className="payslip-brand">
                <img src="/brand/logo.svg" alt="شعار شركة الفارس" />
                <div><strong>الفارس</strong><span>للتجارة واستيراد الأدوات المنزلية</span></div>
              </div>
              <div className="payslip-title">
                <h2>قسيمة راتب</h2>
                <p>بيان تفصيلي بالاستحقاق والصرف</p>
              </div>
            </header>

            <section className="payslip-identity-grid">
              <div><span>اسم العامل</span><strong>{payslipItem.employeeName}</strong></div>
              <div><span>كود العامل</span><strong>{payslipItem.employeeCode}</strong></div>
              <div><span>فترة الاستحقاق</span><strong>{formatDate(details.startsOn)} – {formatDate(details.endsOn)}</strong></div>
              <div><span>حالة الفترة</span><strong>{STATUS_LABELS[details.status]}</strong></div>
            </section>

            <section className="payslip-section">
              <h3>تفاصيل الأجر والخصومات</h3>
              <div className="payslip-lines-table">
                <div className="payslip-line-heading"><span>البيان</span><span>القيمة</span></div>
                {payslipItem.lines.filter(line => line.direction === "addsToEmployeeBalance").map(line => (
                  <div className="payslip-line-row" key={line.id}>
                    <span><strong>{LINE_LABELS[line.type]}</strong><small>{line.description}</small></span>
                    <b>{money(line.amount)}</b>
                  </div>
                ))}
                <div className="payslip-line-row payslip-line-total"><strong>إجمالي الأجور والإضافات</strong><b>{money(payslipItem.grossEarnings)}</b></div>
                {payslipItem.lines.filter(line => line.direction === "reducesEmployeeBalance").map(line => (
                  <div className="payslip-line-row" key={line.id}>
                    <span><strong>{LINE_LABELS[line.type]}</strong><small>{line.description}</small></span>
                    <b className="payslip-deduction">{money(line.amount)}</b>
                  </div>
                ))}
                <div className="payslip-line-row payslip-line-total"><strong>إجمالي الخصومات</strong><b>{money(payslipItem.totalDeductions)}</b></div>
              </div>
            </section>

            <section className="payslip-balance-grid">
              <div><span>صافي المستحق</span><strong>{money(payslipItem.netPayable)}</strong></div>
              <div><span>إجمالي المدفوع</span><strong>{money(payslipItem.paidAmount)}</strong></div>
              <div><span>الرصيد المتبقي</span><strong>{money(payslipItem.balanceDue)}</strong></div>
            </section>

            <section className="payslip-section">
              <h3>سجل الدفعات</h3>
              {payslipItem.payments.length === 0 ? (
                <p className="payslip-empty">لم يتم تسجيل دفعات لهذه القسيمة حتى الآن.</p>
              ) : (
                <div className="payslip-lines-table">
                  <div className="payslip-payment-heading">
                    <span>تاريخ الصرف</span><span>طريقة الدفع</span><span>المرجع</span><span>المبلغ</span>
                  </div>
                  {payslipItem.payments.map(payment => (
                    <div className="payslip-payment-row" key={payment.id}>
                      <span>{formatDateTime(payment.paidAtUtc)}</span>
                      <span>{methodLabel(payment.paymentMethod)}</span>
                      <span>{payment.referenceNumber || "—"}</span>
                      <strong>{money(payment.amount)}</strong>
                    </div>
                  ))}
                </div>
              )}
            </section>

            <footer className="payslip-signatures">
              <div><span>توقيع العامل</span><i /></div>
              <div><span>اعتماد المسؤول</span><i /></div>
              <small>تم إنشاء هذه القسيمة من نظام إدارة العاملين والمرتبات.</small>
            </footer>
          </article>
        </div>
      )}

      {paymentItem && (
        <div className="modal-backdrop" role="presentation">
          <section className="employee-modal payroll-payment-modal" role="dialog" aria-modal="true" aria-labelledby="payroll-payment-title">
            <div className="modal-heading">
              <div><p className="eyebrow">صرف المستحقات</p><h2 id="payroll-payment-title">تسجيل دفعة للعامل</h2></div>
              <button type="button" className="icon-button" onClick={() => setPaymentItem(null)} aria-label="إغلاق" disabled={saving}><X size={18} /></button>
            </div>
            <form className="employee-form" onSubmit={recordPayment}>
              <div className="payroll-payment-employee">
                <strong>{paymentItem.employeeName}</strong>
                <span>{paymentItem.employeeCode}</span>
                <small>المستحق المتبقي: {money(paymentItem.balanceDue)}</small>
              </div>
              <div className="form-field">
                <label htmlFor="payroll-payment-amount">قيمة الدفعة بالجنيه *</label>
                <input id="payroll-payment-amount" type="number" min="0.01"
                  max={paymentItem.balanceDue} step="0.01" value={paymentAmount}
                  onChange={event => setPaymentAmount(event.target.value)} required />
              </div>
              <div className="form-field">
                <label htmlFor="payroll-payment-method">طريقة الدفع *</label>
                <select id="payroll-payment-method" value={paymentMethod}
                  onChange={event => setPaymentMethod(event.target.value as PaymentMethod)}>
                  {PAYMENT_METHODS.map(method => <option key={method.value} value={method.value}>{method.label}</option>)}
                </select>
              </div>
              <div className="form-field">
                <label htmlFor="payroll-payment-reference">رقم مرجعي / إيصال</label>
                <input id="payroll-payment-reference" value={paymentReference}
                  onChange={event => setPaymentReference(event.target.value)}
                  maxLength={100} placeholder="اختياري" />
              </div>
              <p className="payroll-payment-note">يمكن تسجيل أكثر من دفعة حتى تسوية كامل المستحق. لن يقبل النظام دفعة تتجاوز الرصيد المتبقي.</p>
              <div className="modal-actions">
                <button type="button" className="secondary-button" onClick={() => setPaymentItem(null)} disabled={saving}>إلغاء</button>
                <button type="submit" className="primary-button" disabled={saving}>{saving ? "جارٍ تسجيل الدفعة..." : "تأكيد تسجيل الدفعة"}</button>
              </div>
            </form>
          </section>
        </div>
      )}
    </>
  );
}
