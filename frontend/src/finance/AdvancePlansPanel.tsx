import { FormEvent, useCallback, useEffect, useState } from "react";
import { Ban, CalendarClock, Check, RefreshCw, X } from "lucide-react";
import { ApiError, apiRequest, Employee } from "../api";
import { getCairoDate } from "../dateUtils";

type InstallmentFrequency = "weekly" | "biWeekly" | "monthly";
type AdvancePlanStatus = "pending" | "active" | "completed" | "cancelled" | "rejected";

type AdvancePlanInstallment = {
  transactionId: string;
  installmentNumber: number;
  dueDate: string;
  amount: number;
  status: "pending" | "approved" | "rejected" | "reversed";
  isDeductedInPayroll: boolean;
};

type AdvancePlan = {
  id: string;
  employeeId: string;
  employeeCode: string;
  employeeName: string;
  totalAmount: number;
  installmentCount: number;
  frequency: InstallmentFrequency;
  firstDueDate: string;
  status: AdvancePlanStatus;
  description: string;
  settledAmount: number;
  remainingAmount: number;
  settledInstallmentsCount: number;
  createdAtUtc: string;
  approvedAtUtc: string | null;
  installments: AdvancePlanInstallment[];
};

const FREQ_LABELS: Record<InstallmentFrequency, string> = {
  weekly: "أسبوعي",
  biWeekly: "كل أسبوعين",
  monthly: "شهري"
};

const PLAN_STATUS_LABELS: Record<AdvancePlanStatus, string> = {
  pending: "في انتظار الاعتماد",
  active: "سارية",
  completed: "مكتملة السداد",
  cancelled: "ملغاة",
  rejected: "مرفوضة"
};

function money(value: number) {
  return value.toLocaleString("ar-EG", { minimumFractionDigits: 2, maximumFractionDigits: 2 }) + " ج.م";
}

export function AdvancePlansPanel({
  token,
  employees,
  canCreate,
  canReview
}: {
  token: string;
  employees: Employee[];
  canCreate: boolean;
  canReview: boolean;
}) {
  const [plans, setPlans] = useState<AdvancePlan[]>([]);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [busyId, setBusyId] = useState("");
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const [employeeId, setEmployeeId] = useState(employees[0]?.id ?? "");
  const [totalAmount, setTotalAmount] = useState("");
  const [installmentCount, setInstallmentCount] = useState("4");
  const [frequency, setFrequency] = useState<InstallmentFrequency>("weekly");
  const [firstDueDate, setFirstDueDate] = useState(getCairoDate);
  const [description, setDescription] = useState("");
  const [cancellingPlan, setCancellingPlan] = useState<AdvancePlan | null>(null);
  const [cancelReason, setCancelReason] = useState("");

  useEffect(() => {
    if (!employeeId && employees.length > 0) setEmployeeId(employees[0].id);
  }, [employees, employeeId]);

  const load = useCallback(async (preserveNotice = false) => {
    setLoading(true);
    setError("");
    if (!preserveNotice) setNotice("");
    try {
      const data = await apiRequest<AdvancePlan[]>("/api/finance/advance-plans", token);
      setPlans(data);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تحميل خطط تقسيط السُلف.");
    } finally {
      setLoading(false);
    }
  }, [token]);

  useEffect(() => { void load(); }, [load]);

  async function createPlan(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const total = Number(totalAmount);
    const count = Number(installmentCount);
    if (!employeeId || !Number.isFinite(total) || total <= 0 || !Number.isInteger(count) || count < 2 || count > 52) {
      setError("تحقق من قيمة السُلفة وعدد الأقساط (من 2 إلى 52 قسطًا).");
      return;
    }
    setSaving(true);
    setError("");
    setNotice("");
    try {
      await apiRequest("/api/finance/advance-plans", token, {
        method: "POST",
        body: JSON.stringify({
          employeeId,
          totalAmount: total,
          installmentCount: count,
          frequency,
          firstDueDate,
          description: description.trim(),
          idempotencyKey: crypto.randomUUID()
        })
      });
      setTotalAmount("");
      setDescription("");
      await load(true);
      setNotice("تم إنشاء خطة تقسيط السُلفة وإرسالها لاعتماد المدير.");
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر إنشاء خطة السُلفة.");
    } finally {
      setSaving(false);
    }
  }

  async function reviewPlan(planId: string, decision: "approved" | "rejected") {
    setBusyId(planId);
    setError("");
    setNotice("");
    try {
      await apiRequest(`/api/finance/advance-plans/${planId}/review`, token, {
        method: "POST",
        body: JSON.stringify({ decision, notes: null })
      });
      await load(true);
      setNotice(decision === "approved" ? "تم اعتماد خطة تقسيط السُلفة وجميع أقساطها." : "تم رفض خطة السُلفة.");
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر مراجعة خطة السُلفة.");
    } finally {
      setBusyId("");
    }
  }

  async function cancelPlan(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!cancellingPlan) return;
    setSaving(true);
    setError("");
    setNotice("");
    try {
      await apiRequest(`/api/finance/advance-plans/${cancellingPlan.id}/cancel`, token, {
        method: "POST",
        body: JSON.stringify({ reason: cancelReason.trim() })
      });
      setCancellingPlan(null);
      setCancelReason("");
      await load(true);
      setNotice("تم إلغاء الأقساط المتبقية غير المقفلة مع حفظ القيود العكسية في سجل المراجعة.");
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر إلغاء خطة السُلفة.");
    } finally {
      setSaving(false);
    }
  }

  const previewAmount = Number(totalAmount) > 0 && Number(installmentCount) >= 2
    ? (Number(totalAmount) / Number(installmentCount))
    : null;

  return (
    <>
      {error && <div className="inline-error" role="alert">{error}</div>}
      {notice && <div className="inline-success" role="status">{notice}</div>}

      {canCreate && (
        <section className="panel finance-create-panel">
          <div className="schedule-panel-heading">
            <div>
              <h3>إنشاء خطة تقسيط سُلفة</h3>
              <p>يتم توزيع السُلفة تلقائيًا على أقساط مجدولة تدخل كل فترة رواتب في موعدها بدون خصم مزدوج.</p>
            </div>
          </div>
          <form className="finance-create-form" onSubmit={createPlan}>
            <div className="form-field">
              <label>العامل *</label>
              <select value={employeeId} onChange={e => setEmployeeId(e.target.value)} required disabled={employees.length === 0}>
                {employees.map(emp => <option key={emp.id} value={emp.id}>{emp.fullName} — {emp.employeeCode}</option>)}
              </select>
            </div>
            <div className="form-field">
              <label>إجمالي السُلفة (ج.م) *</label>
              <input type="number" min="1" max="100000000" step="0.01" value={totalAmount} onChange={e => setTotalAmount(e.target.value)} required placeholder="2000.00" />
            </div>
            <div className="form-field">
              <label>عدد الأقساط (2–52) *</label>
              <input type="number" min="2" max="52" step="1" value={installmentCount} onChange={e => setInstallmentCount(e.target.value)} required />
            </div>
            <div className="form-field">
              <label>دورية الأقساط *</label>
              <select value={frequency} onChange={e => setFrequency(e.target.value as InstallmentFrequency)}>
                <option value="weekly">أسبوعي (كل 7 أيام)</option>
                <option value="biWeekly">كل أسبوعين (كل 14 يومًا)</option>
                <option value="monthly">شهري</option>
              </select>
            </div>
            <div className="form-field">
              <label>تاريخ أول قسط *</label>
              <input type="date" value={firstDueDate} onChange={e => setFirstDueDate(e.target.value)} required />
            </div>
            <div className="form-field finance-description-field">
              <label>سبب السُلفة / البيان *</label>
              <input value={description} onChange={e => setDescription(e.target.value)} maxLength={800} required placeholder="مثال: سُلفة طارئة على 4 أسابيع..." />
            </div>
            <div className="finance-submit-row">
              <span>
                {previewAmount
                  ? `قيمة القسط التقريبية: ${money(previewAmount)} × ${installmentCount} قسط (${FREQ_LABELS[frequency]})`
                  : "أدخل الإجمالي وعدد الأقساط لحساب قيمة القسط تلقائيًا."}
              </span>
              <button type="submit" className="primary-button" disabled={saving || employees.length === 0}>
                {saving ? "جارٍ الإنشاء..." : "إنشاء خطة التقسيط"}
              </button>
            </div>
          </form>
        </section>
      )}

      <section className="panel finance-ledger-panel">
        <div className="finance-ledger-toolbar">
          <div>
            <h3>خطط تقسيط السُلف</h3>
            <p>{plans.length.toLocaleString("ar-EG")} خطة مسجلة</p>
          </div>
          <button type="button" className="secondary-button" onClick={() => void load()} disabled={loading}>
            <RefreshCw size={15} /> تحديث
          </button>
        </div>

        {loading ? (
          <div className="table-message">جارٍ تحميل خطط التقسيط...</div>
        ) : plans.length === 0 ? (
          <div className="schedule-empty">
            <CalendarClock size={24} />
            <strong>لا توجد خطط تقسيط سُلف بعد</strong>
            <p>يمكنك تقسيط أي سُلفة كبيرة على عدة أسابيع أو شهور من النموذج أعلاه.</p>
          </div>
        ) : (
          <div className="table-wrap">
            <table className="leave-table finance-ledger-table">
              <thead>
                <tr>
                  <th>العامل</th>
                  <th>إجمالي السُلفة</th>
                  <th>الأقساط</th>
                  <th>المسدّد</th>
                  <th>المتبقي</th>
                  <th>البيان</th>
                  <th>الحالة</th>
                  {canReview && <th>الإجراء</th>}
                </tr>
              </thead>
              <tbody>
                {plans.map((plan) => (
                  <tr key={plan.id}>
                    <td><div className="leave-employee"><strong>{plan.employeeName}</strong><small>{plan.employeeCode}</small></div></td>
                    <td className="finance-amount">{money(plan.totalAmount)}</td>
                    <td>{plan.settledInstallmentsCount}/{plan.installmentCount} ({FREQ_LABELS[plan.frequency]})</td>
                    <td>{money(plan.settledAmount)}</td>
                    <td className={plan.remainingAmount > 0 ? "payroll-balance-due" : "payroll-balance-settled"}>{money(plan.remainingAmount)}</td>
                    <td className="finance-description-cell">{plan.description}</td>
                    <td><span className={"leave-status " + (plan.status === "active" || plan.status === "completed" ? "approved" : plan.status)}>{PLAN_STATUS_LABELS[plan.status]}</span></td>
                    {canReview && (
                      <td className="finance-action-cell">
                        {plan.status === "pending" ? (
                          <div className="leave-review-actions">
                            <button type="button" className="leave-approve" disabled={busyId === plan.id} onClick={() => void reviewPlan(plan.id, "approved")}><Check size={14} /> اعتماد</button>
                            <button type="button" className="leave-reject" disabled={busyId === plan.id} onClick={() => void reviewPlan(plan.id, "rejected")}><X size={14} /> رفض</button>
                          </div>
                        ) : plan.status === "active" && plan.remainingAmount > 0 ? (
                          <button type="button" className="finance-reverse-button" onClick={() => { setCancellingPlan(plan); setCancelReason(""); }}>
                            <Ban size={14} /> إلغاء المتبقي
                          </button>
                        ) : <span className="muted-action">—</span>}
                      </td>
                    )}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>

      {cancellingPlan && (
        <div className="modal-backdrop" role="presentation">
          <section className="employee-modal finance-reversal-modal" role="dialog" aria-modal="true" aria-labelledby="cancel-plan-title">
            <div className="modal-heading">
              <div><p className="eyebrow">{cancellingPlan.employeeName}</p><h2 id="cancel-plan-title">إلغاء الأقساط المتبقية</h2></div>
              <button type="button" className="icon-button" onClick={() => setCancellingPlan(null)} disabled={saving} aria-label="إغلاق"><X size={18} /></button>
            </div>
            <form className="employee-form" onSubmit={cancelPlan}>
              <div className="form-field">
                <label>سبب الإلغاء *</label>
                <input value={cancelReason} onChange={e => setCancelReason(e.target.value)} maxLength={1000} required placeholder="مثال: سداد نقدي مبكر من العامل..." />
              </div>
              <p className="finance-reversal-warning">سيتم عكس الأقساط غير الداخلة في فترات رواتب معتمدة فقط، مع الإبقاء على الأقساط المخصومة سابقًا.</p>
              <div className="modal-actions">
                <button type="button" className="secondary-button" onClick={() => setCancellingPlan(null)} disabled={saving}>تراجع</button>
                <button type="submit" className="primary-button" disabled={saving}>{saving ? "جارٍ التنفيذ..." : "تأكيد الإلغاء"}</button>
              </div>
            </form>
          </section>
        </div>
      )}
    </>
  );
}
