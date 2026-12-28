import { FormEvent, useCallback, useEffect, useState } from "react";
import { Ban, Check, CircleDollarSign, ClipboardList, CreditCard, FileText, RefreshCw, RotateCcw, Wallet, X } from "lucide-react";
import { ApiError, apiRequest, PayCycle } from "./api";
import { getCairoBiWeekRange, getCairoMonthRange, getCairoWeekRange } from "./dateUtils";
import { BulkPaymentModal } from "./payroll/BulkPaymentModal";
import { PaymentModal } from "./payroll/PaymentModal";
import { PayrollBreakdown } from "./payroll/PayrollBreakdown";
import { PayslipModal } from "./payroll/PayslipModal";
import {
  PAY_CYCLE_LABELS,
  PaymentMethod,
  PayrollItem,
  PayrollPeriod,
  PayrollPeriodDetails,
  STATUS_LABELS,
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
  const initialWeek = getCairoWeekRange(0);
  const [periodStart, setPeriodStart] = useState(initialWeek.startsOn);
  const [periodEnd, setPeriodEnd] = useState(initialWeek.endsOn);
  const [payCycle, setPayCycle] = useState<PayCycle>("weekly");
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
  const [paymentIdempotencyKey, setPaymentIdempotencyKey] = useState("");
  const [showBulkPay, setShowBulkPay] = useState(false);
  const [bulkMethod, setBulkMethod] = useState<PaymentMethod>("cash");
  const [bulkReference, setBulkReference] = useState("");
  const [bulkIdempotencyKey, setBulkIdempotencyKey] = useState("");
  const [showCancelModal, setShowCancelModal] = useState(false);
  const [cancelReason, setCancelReason] = useState("");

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

  function applyPreset(preset: "thisWeek" | "lastWeek" | "biWeek" | "thisMonth" | "lastMonth") {
    if (preset === "thisWeek") {
      const range = getCairoWeekRange(0);
      setPeriodStart(range.startsOn);
      setPeriodEnd(range.endsOn);
      setPayCycle("weekly");
    } else if (preset === "lastWeek") {
      const range = getCairoWeekRange(-1);
      setPeriodStart(range.startsOn);
      setPeriodEnd(range.endsOn);
      setPayCycle("weekly");
    } else if (preset === "biWeek") {
      const range = getCairoBiWeekRange(0);
      setPeriodStart(range.startsOn);
      setPeriodEnd(range.endsOn);
      setPayCycle("biWeekly");
    } else if (preset === "thisMonth") {
      const range = getCairoMonthRange(0);
      setPeriodStart(range.startsOn);
      setPeriodEnd(range.endsOn);
      setPayCycle("monthly");
    } else {
      const range = getCairoMonthRange(-1);
      setPeriodStart(range.startsOn);
      setPeriodEnd(range.endsOn);
      setPayCycle("monthly");
    }
  }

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
        body: JSON.stringify({ startsOn: periodStart, endsOn: periodEnd, payCycle })
      });
      await loadPeriods();
      setSelectedPeriodId(result.id);
      setNotice(`تم إنشاء فترة رواتب (${PAY_CYCLE_LABELS[payCycle]}) كمسودة. احسبها بعد مراجعة الحضور والسياسات.`);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر إنشاء فترة الرواتب.");
    } finally {
      setSaving(false);
    }
  }

  async function runPeriodAction(action: "calculate" | "recalculate" | "approve") {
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
      setNotice(
        action === "calculate"
          ? "تم حساب كشف الرواتب وحفظ تفاصيل البنود."
          : action === "recalculate"
            ? "تمت إعادة حساب كشف الرواتب بناءً على أحدث بيانات الحضور والحركات المالية."
            : "تم اعتماد فترة الرواتب، ويمكن الآن تسجيل الدفعات أو الصرف الجماعي."
      );
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تنفيذ الإجراء على فترة الرواتب.");
    } finally {
      setBusyAction("");
    }
  }

  async function cancelPeriod(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!details) return;
    const trimmed = cancelReason.trim();
    if (!trimmed) {
      setError("سبب إلغاء الفترة مطلوب.");
      return;
    }
    setSaving(true);
    setError("");
    setNotice("");
    try {
      await apiRequest(`/api/payroll/periods/${details.id}/cancel`, token, {
        method: "POST",
        body: JSON.stringify({ reason: trimmed })
      });
      setShowCancelModal(false);
      setCancelReason("");
      await Promise.all([loadPeriods(), loadDetails(details.id, true)]);
      setNotice("تم إلغاء فترة الرواتب، ويمكن إنشاء فترة جديدة لنفس التواريخ عند الحاجة.");
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر إلغاء فترة الرواتب.");
    } finally {
      setSaving(false);
    }
  }

  function openPayment(item: PayrollItem) {
    setPaymentItem(item);
    setPaymentAmount(item.balanceDue.toFixed(2));
    setPaymentMethod("cash");
    setPaymentReference("");
    setPaymentIdempotencyKey(crypto.randomUUID());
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
            referenceNumber: paymentReference.trim() || null,
            idempotencyKey: paymentIdempotencyKey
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

  function openBulkPay() {
    setBulkMethod("cash");
    setBulkReference("");
    setBulkIdempotencyKey(crypto.randomUUID().replace(/-/g, "").slice(0, 32));
    setShowBulkPay(true);
    setError("");
    setNotice("");
  }

  async function executeBulkPay(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!details) return;
    setSaving(true);
    setError("");
    setNotice("");
    try {
      const result = await apiRequest<{ paidCount: number; totalPaidAmount: number }>(
        `/api/payroll/periods/${details.id}/bulk-pay`,
        token,
        {
          method: "POST",
          body: JSON.stringify({
            paymentMethod: bulkMethod,
            referenceNumber: bulkReference.trim() || null,
            idempotencyKey: bulkIdempotencyKey
          })
        }
      );
      setShowBulkPay(false);
      await Promise.all([loadPeriods(), loadDetails(details.id, true)]);
      setNotice(`تم الصرف الجماعي بنجاح لعدد ${result.paidCount.toLocaleString("ar-EG")} عامل بإجمالي ${money(result.totalPaidAmount)}.`);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تنفيذ الصرف الجماعي.");
    } finally {
      setSaving(false);
    }
  }

  const totals = details?.items.reduce((result, item) => ({
    gross: result.gross + item.grossEarnings,
    deductions: result.deductions + item.totalDeductions,
    net: result.net + item.netPayable,
    paid: result.paid + item.paidAmount,
    due: result.due + Math.max(item.balanceDue, 0),
    payableCount: result.payableCount + (item.balanceDue > 0 ? 1 : 0)
  }), { gross: 0, deductions: 0, net: 0, paid: 0, due: 0, payableCount: 0 }) ?? {
    gross: 0, deductions: 0, net: 0, paid: 0, due: 0, payableCount: 0
  };

  return (
    <>
      <div className="payroll-intro">
        <div>
          <p className="eyebrow">الحسابات</p>
          <h2>إدارة المرتبات</h2>
          <p className="muted">إنشاء فترات الرواتب الأسبوعية أو نصف الشهرية أو الشهرية، وحسابها وإعادة حسابها واعتمادها وصرفها.</p>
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
            <div>
              <h3>إنشاء فترة رواتب</h3>
              <p>يمكن تشغيل فترات أسبوعية وشهرية بالتوازي دون تعارض، أو اختيار «كل العاملين» لفترة شاملة.</p>
            </div>
          </div>
          <div className="payroll-presets" role="group" aria-label="اختيار سريع لمدة الفترة">
            <button type="button" className="preset-chip" onClick={() => applyPreset("thisWeek")}>الأسبوع الحالي</button>
            <button type="button" className="preset-chip" onClick={() => applyPreset("lastWeek")}>الأسبوع الماضي</button>
            <button type="button" className="preset-chip" onClick={() => applyPreset("biWeek")}>أسبوعان</button>
            <button type="button" className="preset-chip" onClick={() => applyPreset("thisMonth")}>الشهر الحالي</button>
            <button type="button" className="preset-chip" onClick={() => applyPreset("lastMonth")}>الشهر الماضي</button>
          </div>
          <form className="payroll-create-form payroll-create-form-extended" onSubmit={createPeriod}>
            <div className="form-field">
              <label htmlFor="payroll-cycle">دورة القبض *</label>
              <select
                id="payroll-cycle"
                value={payCycle}
                onChange={event => setPayCycle(event.target.value as PayCycle)}
              >
                <option value="weekly">أسبوعي (عمال الأسبوعي فقط)</option>
                <option value="biWeekly">نصف شهري</option>
                <option value="monthly">شهري (موظفو الشهري فقط)</option>
                <option value="all">كل العاملين النشطين</option>
              </select>
            </div>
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
              <thead><tr><th>الفترة</th><th>دورة القبض</th><th>عدد العاملين</th><th>إجمالي المستحقات</th><th>المدفوع</th><th>الحالة</th><th>عرض</th></tr></thead>
              <tbody>
                {periods.map(period => (
                  <tr key={period.id} className={selectedPeriodId === period.id ? "payroll-selected-row" : ""}>
                    <td><strong>{formatDate(period.startsOn)} – {formatDate(period.endsOn)}</strong></td>
                    <td><span className="cycle-badge">{PAY_CYCLE_LABELS[period.payCycle ?? "all"]}</span></td>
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
              <p className="eyebrow">كشف الفترة · {PAY_CYCLE_LABELS[details.payCycle ?? "all"]}</p>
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
              {details.status === "calculated" && canCalculate && (
                <button type="button" className="secondary-button" disabled={!!busyAction}
                  onClick={() => void runPeriodAction("recalculate")}>
                  <RotateCcw size={15} /> {busyAction === "recalculate" ? "جارٍ إعادة الحساب..." : "إعادة الحساب"}
                </button>
              )}
              {details.status === "calculated" && canApprove && (
                <button type="button" className="primary-button" disabled={!!busyAction}
                  onClick={() => void runPeriodAction("approve")}>
                  <Check size={15} /> {busyAction === "approve" ? "جارٍ الاعتماد..." : "اعتماد الفترة"}
                </button>
              )}
              {(details.status === "draft" || details.status === "calculated") && canCreatePeriod && (
                <button type="button" className="danger-outline-button" disabled={!!busyAction}
                  onClick={() => { setCancelReason(""); setShowCancelModal(true); }}>
                  <Ban size={15} /> إلغاء الفترة
                </button>
              )}
              {(details.status === "approved" || details.status === "partiallyPaid") && canRecordPayments && totals.payableCount > 0 && (
                <button type="button" className="primary-button" onClick={openBulkPay}>
                  <CreditCard size={15} /> صرف جماعي للمتبقي ({money(totals.due)})
                </button>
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

      {showBulkPay && details && (
        <BulkPaymentModal
          payableCount={totals.payableCount}
          totalDue={totals.due}
          method={bulkMethod}
          reference={bulkReference}
          saving={saving}
          onMethodChange={setBulkMethod}
          onReferenceChange={setBulkReference}
          onClose={() => setShowBulkPay(false)}
          onSubmit={executeBulkPay}
        />
      )}

      {showCancelModal && details && (
        <div className="modal-backdrop" role="presentation" onMouseDown={event => { if (event.target === event.currentTarget && !saving) setShowCancelModal(false); }}>
          <section className="employee-modal finance-reversal-modal" role="dialog" aria-modal="true" aria-labelledby="cancel-period-title">
            <div className="modal-heading">
              <div><p className="eyebrow">إدارة المرتبات</p><h2 id="cancel-period-title">إلغاء فترة الرواتب</h2></div>
              <button type="button" className="icon-button" onClick={() => setShowCancelModal(false)} disabled={saving} aria-label="إغلاق"><X size={18} /></button>
            </div>
            <form className="employee-form" onSubmit={cancelPeriod}>
              <div className="form-field">
                <label htmlFor="cancel-period-reason">سبب الإلغاء *</label>
                <input id="cancel-period-reason" value={cancelReason} onChange={event => setCancelReason(event.target.value)} maxLength={1000} required placeholder="مثال: تصحيح تواريخ الفترة أو دورة القبض..." />
              </div>
              <p className="finance-reversal-warning">سيتم وسم الفترة كملغاة في سجل المراجعة وإتاحة إنشاء فترة جديدة لنفس التواريخ.</p>
              <div className="modal-actions">
                <button type="button" className="secondary-button" onClick={() => setShowCancelModal(false)} disabled={saving}>تراجع</button>
                <button type="submit" className="primary-button" disabled={saving}>{saving ? "جارٍ الإلغاء..." : "تأكيد إلغاء الفترة"}</button>
              </div>
            </form>
          </section>
        </div>
      )}
    </>
  );
}
