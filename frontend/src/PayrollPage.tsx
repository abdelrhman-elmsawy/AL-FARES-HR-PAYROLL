import { FormEvent, useCallback, useEffect, useState } from "react";
import { Check, CircleDollarSign, ClipboardList, CreditCard, FileText, RefreshCw, Wallet } from "lucide-react";
import { ApiError, apiRequest } from "./api";
import { PaymentModal } from "./payroll/PaymentModal";
import { PayrollBreakdown } from "./payroll/PayrollBreakdown";
import { PayslipModal } from "./payroll/PayslipModal";
import {
  PaymentMethod,
  PayrollItem,
  PayrollPeriod,
  PayrollPeriodDetails,
  STATUS_LABELS,
  cairoDate,
  formatDate,
  money
} from "./payroll/types";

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

          <PayrollBreakdown items={details.items} />
        </>
      )}

      {!details && !detailsLoading && selectedPeriodId && (
        <div className="table-message">تعذر تحميل كشف الفترة المحددة.</div>
      )}

      {payslipItem && details && (
        <PayslipModal item={payslipItem} details={details} onClose={() => setPayslipItem(null)} />
      )}

      {paymentItem && (
        <PaymentModal
          item={paymentItem}
          amount={paymentAmount}
          method={paymentMethod}
          reference={paymentReference}
          saving={saving}
          onAmountChange={setPaymentAmount}
          onMethodChange={setPaymentMethod}
          onReferenceChange={setPaymentReference}
          onClose={() => setPaymentItem(null)}
          onSubmit={recordPayment}
        />
      )}
    </>
  );
}
