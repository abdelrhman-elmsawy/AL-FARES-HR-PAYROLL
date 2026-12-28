import { FormEvent, useState } from "react";
import { X } from "lucide-react";
import { ApiError, apiRequest, EmployeePayCycle, WageType } from "../api";
import { getCairoDate } from "../dateUtils";

type FormState = {
  employeeCode: string;
  fullName: string;
  phoneNumber: string;
  hireDate: string;
  effectiveFrom: string;
  wageType: WageType;
  payCycle: EmployeePayCycle;
  salaryAmount: string;
  monthlyDayDivisor: string;
  weeklyDayDivisor: string;
  dailyHours: string;
  lateDeductionMode: "recordOnly" | "perMinute" | "perHour" | "fixedAmount";
  lateDeductionRate: string;
  graceMinutes: string;
  absenceDeductionMode: "recordOnly" | "perScheduledDay" | "fixedAmount";
  absenceDeductionRate: string;
  overtimeMode: "unpaid" | "standardHourly" | "multiplier" | "fixedAmount";
  overtimeRate: string;
  overtimeMultiplier: string;
  lunchIsPaid: boolean;
  personalPermissionIsPaid: boolean;
  requiresOvertimeApproval: boolean;
};

function createInitialForm(): FormState {
  const today = getCairoDate();
  return {
    employeeCode: "",
    fullName: "",
    phoneNumber: "",
    hireDate: today,
    effectiveFrom: today,
    wageType: "monthly",
    payCycle: "monthly",
    salaryAmount: "",
    monthlyDayDivisor: "26",
    weeklyDayDivisor: "6",
    dailyHours: "8",
    lateDeductionMode: "recordOnly",
    lateDeductionRate: "",
    graceMinutes: "0",
    absenceDeductionMode: "recordOnly",
    absenceDeductionRate: "",
    overtimeMode: "unpaid",
    overtimeRate: "",
    overtimeMultiplier: "1.5",
    lunchIsPaid: false,
    personalPermissionIsPaid: false,
    requiresOvertimeApproval: true
  };
}

export function CreateEmployeeModal({ token, onClose, onCreated }: {
  token: string;
  onClose: () => void;
  onCreated: () => Promise<void>;
}) {
  const [form, setForm] = useState<FormState>(createInitialForm);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");

  function update<K extends keyof FormState>(key: K, value: FormState[K]) {
    setForm((current) => {
      const next = { ...current, [key]: value };
      if (key === "wageType") {
        if (value === "weekly") next.payCycle = "weekly";
        else if (value === "monthly") next.payCycle = "monthly";
      }
      return next;
    });
  }

  function numberOrNull(value: string): number | null {
    if (!value.trim()) return null;
    const parsed = Number(value);
    return Number.isFinite(parsed) ? parsed : null;
  }

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setSaving(true);
    setError("");

    const salary = numberOrNull(form.salaryAmount);
    const payload = {
      employeeCode: form.employeeCode.trim(),
      fullName: form.fullName.trim(),
      phoneNumber: form.phoneNumber.trim() || null,
      hireDate: form.hireDate,
      effectiveFrom: form.effectiveFrom,
      wageType: form.wageType,
      payCycle: form.payCycle,
      monthlySalary: form.wageType === "monthly" ? salary : null,
      weeklySalary: form.wageType === "weekly" ? salary : null,
      dailyRate: form.wageType === "daily" ? salary : null,
      hourlyRate: form.wageType === "hourly" ? salary : null,
      monthlyDayDivisor: form.wageType === "monthly" ? numberOrNull(form.monthlyDayDivisor) : null,
      weeklyDayDivisor: form.wageType === "weekly" ? numberOrNull(form.weeklyDayDivisor) : null,
      dailyHours: numberOrNull(form.dailyHours),
      lateDeductionMode: form.lateDeductionMode,
      lateDeductionRate: form.lateDeductionMode === "recordOnly" ? null : numberOrNull(form.lateDeductionRate),
      graceMinutes: Number(form.graceMinutes),
      absenceDeductionMode: form.absenceDeductionMode,
      absenceDeductionRate: form.absenceDeductionMode === "fixedAmount" ? numberOrNull(form.absenceDeductionRate) : null,
      overtimeMode: form.overtimeMode,
      overtimeRate: ["standardHourly", "fixedAmount"].includes(form.overtimeMode) ? numberOrNull(form.overtimeRate) : null,
      overtimeMultiplier: form.overtimeMode === "multiplier" ? numberOrNull(form.overtimeMultiplier) : null,
      lunchIsPaid: form.lunchIsPaid,
      personalPermissionIsPaid: form.personalPermissionIsPaid,
      requiresOvertimeApproval: form.requiresOvertimeApproval
    };

    try {
      await apiRequest("/api/employees", token, { method: "POST", body: JSON.stringify(payload) });
      await onCreated();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر حفظ بيانات العامل.");
    } finally {
      setSaving(false);
    }
  }

  const salaryLabel =
    form.wageType === "monthly" ? "الراتب الشهري (ج.م) *" :
    form.wageType === "weekly" ? "الأجر الأسبوعي الثابت (ج.م) *" :
    form.wageType === "daily" ? "قيمة اليومية (ج.م) *" :
    "قيمة الساعة (ج.م) *";

  return (
    <div className="modal-backdrop" role="presentation" onMouseDown={(event) => { if (event.target === event.currentTarget && !saving) onClose(); }}>
      <section className="employee-modal" role="dialog" aria-modal="true" aria-labelledby="create-employee-title">
        <div className="modal-heading">
          <div><span className="eyebrow">ملف وظيفي جديد</span><h2 id="create-employee-title">إضافة عامل</h2></div>
          <button type="button" className="icon-button" onClick={onClose} disabled={saving} aria-label="إغلاق"><X size={18} /></button>
        </div>

        <form onSubmit={submit} className="employee-form">
          <div className="form-section-title">البيانات الأساسية</div>
          <div className="form-grid">
            <div className="form-field"><label>كود العامل *</label><input value={form.employeeCode} onChange={(e) => update("employeeCode", e.target.value)} maxLength={30} required /></div>
            <div className="form-field"><label>اسم العامل بالكامل *</label><input value={form.fullName} onChange={(e) => update("fullName", e.target.value)} maxLength={150} required /></div>
            <div className="form-field"><label>رقم الهاتف</label><input value={form.phoneNumber} onChange={(e) => update("phoneNumber", e.target.value)} maxLength={30} /></div>
            <div className="form-field"><label>تاريخ التعيين *</label><input type="date" value={form.hireDate} onChange={(e) => update("hireDate", e.target.value)} required /></div>
          </div>

          <div className="form-section-title">نظام الأجر ودورة القبض</div>
          <div className="form-grid">
            <div className="form-field"><label>نوع الأجر *</label>
              <select value={form.wageType} onChange={(e) => update("wageType", e.target.value as WageType)}>
                <option value="monthly">شهري</option>
                <option value="weekly">أسبوعي ثابت</option>
                <option value="daily">يومي</option>
                <option value="hourly">بالساعة</option>
              </select>
            </div>
            <div className="form-field"><label>دورة القبض *</label>
              <select value={form.payCycle} onChange={(e) => update("payCycle", e.target.value as EmployeePayCycle)}>
                <option value="weekly">قبض أسبوعي</option>
                <option value="biWeekly">قبض نصف شهري</option>
                <option value="monthly">قبض شهري</option>
              </select>
            </div>
            <div className="form-field"><label>{salaryLabel}</label>
              <input type="number" min="0.01" step="0.01" value={form.salaryAmount} onChange={(e) => update("salaryAmount", e.target.value)} required />
            </div>
            <div className="form-field"><label>تاريخ سريان سياسة الأجر *</label><input type="date" value={form.effectiveFrom} onChange={(e) => update("effectiveFrom", e.target.value)} required /></div>
            {form.wageType === "monthly" && <div className="form-field"><label>مقسوم الراتب على كام يوم؟</label><input type="number" min="1" step="0.5" value={form.monthlyDayDivisor} onChange={(e) => update("monthlyDayDivisor", e.target.value)} /></div>}
            {form.wageType === "weekly" && <div className="form-field"><label>أيام العمل في الأسبوع (للغياب والإضافي)</label><input type="number" min="1" max="7" step="0.5" value={form.weeklyDayDivisor} onChange={(e) => update("weeklyDayDivisor", e.target.value)} /></div>}
            <div className="form-field"><label>ساعات العمل المدفوعة يوميًا</label><input type="number" min="0.25" step="0.25" value={form.dailyHours} onChange={(e) => update("dailyHours", e.target.value)} /></div>
          </div>

          <div className="form-section-title">التأخير والغياب</div>
          <div className="form-grid">
            <div className="form-field"><label>طريقة خصم التأخير</label>
              <select value={form.lateDeductionMode} onChange={(e) => update("lateDeductionMode", e.target.value as FormState["lateDeductionMode"])}>
                <option value="recordOnly">تسجيل فقط بدون خصم</option><option value="perMinute">خصم لكل دقيقة</option><option value="perHour">خصم لكل ساعة</option><option value="fixedAmount">مبلغ ثابت لكل واقعة</option>
              </select>
            </div>
            {form.lateDeductionMode !== "recordOnly" && <div className="form-field"><label>قيمة الخصم (ج.م)</label><input type="number" min="0.01" step="0.01" value={form.lateDeductionRate} onChange={(e) => update("lateDeductionRate", e.target.value)} required /></div>}
            <div className="form-field"><label>فترة السماح بالدقائق</label><input type="number" min="0" step="1" value={form.graceMinutes} onChange={(e) => update("graceMinutes", e.target.value)} /></div>
            <div className="form-field"><label>طريقة خصم الغياب</label>
              <select value={form.absenceDeductionMode} onChange={(e) => update("absenceDeductionMode", e.target.value as FormState["absenceDeductionMode"])}>
                <option value="recordOnly">تسجيل فقط بدون خصم</option><option value="perScheduledDay">خصم يوم العمل المقرر</option><option value="fixedAmount">خصم مبلغ ثابت</option>
              </select>
            </div>
            {form.absenceDeductionMode === "fixedAmount" && <div className="form-field"><label>قيمة خصم الغياب (ج.م)</label><input type="number" min="0.01" step="0.01" value={form.absenceDeductionRate} onChange={(e) => update("absenceDeductionRate", e.target.value)} required /></div>}
          </div>

          <div className="form-section-title">العمل الإضافي</div>
          <div className="form-grid">
            <div className="form-field"><label>طريقة حساب الإضافي</label>
              <select value={form.overtimeMode} onChange={(e) => update("overtimeMode", e.target.value as FormState["overtimeMode"])}>
                <option value="unpaid">بدون مقابل</option><option value="standardHourly">سعر ساعة إضافي ثابت</option><option value="multiplier">مضاعف سعر الساعة</option><option value="fixedAmount">مبلغ ثابت</option>
              </select>
            </div>
            {["standardHourly", "fixedAmount"].includes(form.overtimeMode) && <div className="form-field"><label>قيمة الإضافي (ج.م)</label><input type="number" min="0.01" step="0.01" value={form.overtimeRate} onChange={(e) => update("overtimeRate", e.target.value)} required /></div>}
            {form.overtimeMode === "multiplier" && <div className="form-field"><label>معامل الإضافي</label><input type="number" min="0.01" step="0.01" value={form.overtimeMultiplier} onChange={(e) => update("overtimeMultiplier", e.target.value)} required /></div>}
          </div>

          <div className="form-section-title">سياسات الغداء والاستئذان</div>
          <div className="policy-checkboxes">
            <label><input type="checkbox" checked={form.lunchIsPaid} onChange={(e) => update("lunchIsPaid", e.target.checked)} /> وقت الغداء مدفوع</label>
            <label><input type="checkbox" checked={form.personalPermissionIsPaid} onChange={(e) => update("personalPermissionIsPaid", e.target.checked)} /> الاستئذان الشخصي مدفوع</label>
            <label><input type="checkbox" checked={form.requiresOvertimeApproval} onChange={(e) => update("requiresOvertimeApproval", e.target.checked)} /> الإضافي يحتاج موافقة مسبقة</label>
          </div>

          {error && <div className="inline-error" role="alert">{error}</div>}
          <div className="modal-actions">
            <button type="button" className="secondary-button" onClick={onClose} disabled={saving}>إلغاء</button>
            <button type="submit" className="primary-button" disabled={saving}>{saving ? "جارٍ الحفظ..." : "حفظ ملف العامل"}</button>
          </div>
        </form>
      </section>
    </div>
  );
}
