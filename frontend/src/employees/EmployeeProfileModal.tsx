import { FormEvent, useCallback, useEffect, useState } from "react";
import { Plus, UserCog, Wallet, X } from "lucide-react";
import { ApiError, apiRequest, Employee, EmployeeDetails, EmployeePayCycle, SalaryRuleDetails, WageType } from "../api";
import { getCairoDate } from "../dateUtils";

const WAGE_LABELS: Record<WageType, string> = {
  monthly: "شهري",
  weekly: "أسبوعي ثابت",
  daily: "يومي",
  hourly: "بالساعة"
};

const CYCLE_LABELS: Record<EmployeePayCycle, string> = {
  monthly: "قبض شهري",
  weekly: "قبض أسبوعي",
  biWeekly: "قبض نصف شهري"
};

function ruleAmountText(rule: SalaryRuleDetails): string {
  const val =
    rule.wageType === "monthly" ? rule.monthlySalary :
    rule.wageType === "weekly" ? rule.weeklySalary :
    rule.wageType === "daily" ? rule.dailyRate :
    rule.hourlyRate;
  return (val ?? 0).toLocaleString("ar-EG", { minimumFractionDigits: 2, maximumFractionDigits: 2 }) + " ج.م";
}

export function EmployeeProfileModal({
  token,
  employee,
  canManage,
  onClose,
  onUpdated
}: {
  token: string;
  employee: Employee;
  canManage: boolean;
  onClose: () => void;
  onUpdated: (message: string) => Promise<void>;
}) {
  const [tab, setTab] = useState<"profile" | "policies">("profile");
  const [details, setDetails] = useState<EmployeeDetails | null>(null);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");
  const [fullName, setFullName] = useState(employee.fullName);
  const [phoneNumber, setPhoneNumber] = useState(employee.phoneNumber ?? "");
  const [status, setStatus] = useState<Employee["status"]>(employee.status);
  const [profileReason, setProfileReason] = useState("");

  // New salary policy form
  const [showAddPolicy, setShowAddPolicy] = useState(false);
  const [effectiveFrom, setEffectiveFrom] = useState(getCairoDate);
  const [wageType, setWageType] = useState<WageType>("monthly");
  const [payCycle, setPayCycle] = useState<EmployeePayCycle>("monthly");
  const [salaryAmount, setSalaryAmount] = useState("");
  const [monthlyDayDivisor, setMonthlyDayDivisor] = useState("26");
  const [weeklyDayDivisor, setWeeklyDayDivisor] = useState("6");
  const [dailyHours, setDailyHours] = useState("8");
  const [lateMode, setLateMode] = useState<SalaryRuleDetails["lateDeductionMode"]>("recordOnly");
  const [lateRate, setLateRate] = useState("");
  const [graceMinutes, setGraceMinutes] = useState("0");
  const [absenceMode, setAbsenceMode] = useState<SalaryRuleDetails["absenceDeductionMode"]>("recordOnly");
  const [absenceRate, setAbsenceRate] = useState("");
  const [overtimeMode, setOvertimeMode] = useState<SalaryRuleDetails["overtimeMode"]>("unpaid");
  const [overtimeRate, setOvertimeRate] = useState("");
  const [overtimeMultiplier, setOvertimeMultiplier] = useState("1.5");
  const [lunchIsPaid, setLunchIsPaid] = useState(false);
  const [permissionIsPaid, setPermissionIsPaid] = useState(false);
  const [requiresOvertimeApproval, setRequiresOvertimeApproval] = useState(true);
  const [policyReason, setPolicyReason] = useState("");

  const loadDetails = useCallback(async () => {
    setLoading(true);
    setError("");
    try {
      const data = await apiRequest<EmployeeDetails>(`/api/employees/${employee.id}`, token);
      setDetails(data);
      const latest = data.salaryRules[0];
      if (latest) {
        setWageType(latest.wageType);
        setPayCycle(latest.payCycle);
        const amount = latest.wageType === "monthly" ? latest.monthlySalary
          : latest.wageType === "weekly" ? latest.weeklySalary
          : latest.wageType === "daily" ? latest.dailyRate
          : latest.hourlyRate;
        setSalaryAmount(amount != null ? String(amount) : "");
        setMonthlyDayDivisor(latest.monthlyDayDivisor != null ? String(latest.monthlyDayDivisor) : "26");
        setWeeklyDayDivisor(latest.weeklyDayDivisor != null ? String(latest.weeklyDayDivisor) : "6");
        setDailyHours(latest.dailyHours != null ? String(latest.dailyHours) : "8");
        setLateMode(latest.lateDeductionMode);
        setLateRate(latest.lateDeductionRate != null ? String(latest.lateDeductionRate) : "");
        setGraceMinutes(String(latest.graceMinutes));
        setAbsenceMode(latest.absenceDeductionMode);
        setAbsenceRate(latest.absenceDeductionRate != null ? String(latest.absenceDeductionRate) : "");
        setOvertimeMode(latest.overtimeMode);
        setOvertimeRate(latest.overtimeRate != null ? String(latest.overtimeRate) : "");
        setOvertimeMultiplier(latest.overtimeMultiplier != null ? String(latest.overtimeMultiplier) : "1.5");
        setLunchIsPaid(latest.lunchIsPaid);
        setPermissionIsPaid(latest.personalPermissionIsPaid);
        setRequiresOvertimeApproval(latest.requiresOvertimeApproval);
      }
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تحميل تفاصيل ملف العامل.");
    } finally {
      setLoading(false);
    }
  }, [employee.id, token]);

  useEffect(() => { void loadDetails(); }, [loadDetails]);

  function num(value: string): number | null {
    if (!value.trim()) return null;
    const parsed = Number(value);
    return Number.isFinite(parsed) ? parsed : null;
  }

  async function saveProfile(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setSaving(true);
    setError("");
    try {
      await apiRequest(`/api/employees/${employee.id}`, token, {
        method: "PUT",
        body: JSON.stringify({
          fullName: fullName.trim(),
          phoneNumber: phoneNumber.trim() || null,
          status,
          reason: profileReason.trim() || null
        })
      });
      await onUpdated(`تم تحديث بيانات العامل ${fullName.trim()} بنجاح.`);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تحديث بيانات العامل.");
    } finally {
      setSaving(false);
    }
  }

  async function addSalaryPolicy(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setSaving(true);
    setError("");
    const amount = num(salaryAmount);
    try {
      await apiRequest(`/api/employees/${employee.id}/salary-rules`, token, {
        method: "POST",
        body: JSON.stringify({
          effectiveFrom,
          wageType,
          payCycle,
          monthlySalary: wageType === "monthly" ? amount : null,
          weeklySalary: wageType === "weekly" ? amount : null,
          dailyRate: wageType === "daily" ? amount : null,
          hourlyRate: wageType === "hourly" ? amount : null,
          monthlyDayDivisor: wageType === "monthly" ? num(monthlyDayDivisor) : null,
          weeklyDayDivisor: wageType === "weekly" ? num(weeklyDayDivisor) : null,
          dailyHours: num(dailyHours),
          lateDeductionMode: lateMode,
          lateDeductionRate: lateMode === "recordOnly" ? null : num(lateRate),
          graceMinutes: Number(graceMinutes),
          absenceDeductionMode: absenceMode,
          absenceDeductionRate: absenceMode === "fixedAmount" ? num(absenceRate) : null,
          overtimeMode,
          overtimeRate: ["standardHourly", "fixedAmount"].includes(overtimeMode) ? num(overtimeRate) : null,
          overtimeMultiplier: overtimeMode === "multiplier" ? num(overtimeMultiplier) : null,
          lunchIsPaid,
          personalPermissionIsPaid: permissionIsPaid,
          requiresOvertimeApproval,
          reason: policyReason.trim() || null
        })
      });
      setShowAddPolicy(false);
      setPolicyReason("");
      await loadDetails();
      await onUpdated(`تم إضافة سياسة أجر جديدة للعامل ${employee.fullName} اعتبارًا من ${effectiveFrom}.`);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر إضافة سياسة الأجر.");
    } finally {
      setSaving(false);
    }
  }

  return (
    <div className="modal-backdrop" role="presentation" onMouseDown={(event) => { if (event.target === event.currentTarget && !saving) onClose(); }}>
      <section className="employee-modal employee-profile-modal" role="dialog" aria-modal="true" aria-labelledby="employee-profile-title">
        <div className="modal-heading">
          <div>
            <span className="eyebrow">ملف العامل · {employee.employeeCode}</span>
            <h2 id="employee-profile-title">{employee.fullName}</h2>
          </div>
          <button type="button" className="icon-button" onClick={onClose} disabled={saving} aria-label="إغلاق"><X size={18} /></button>
        </div>

        <div className="modal-tabs" role="tablist">
          <button type="button" role="tab" aria-selected={tab === "profile"} className={`tab-button ${tab === "profile" ? "active" : ""}`} onClick={() => setTab("profile")}>
            <UserCog size={15} /> البيانات والحالة
          </button>
          <button type="button" role="tab" aria-selected={tab === "policies"} className={`tab-button ${tab === "policies" ? "active" : ""}`} onClick={() => setTab("policies")}>
            <Wallet size={15} /> سياسات الأجر ({details?.salaryRules.length ?? 0})
          </button>
        </div>

        {error && <div className="inline-error" role="alert">{error}</div>}

        {tab === "profile" ? (
          <form className="employee-form" onSubmit={saveProfile}>
            <div className="form-grid">
              <div className="form-field">
                <label htmlFor="edit-emp-name">اسم العامل بالكامل *</label>
                <input id="edit-emp-name" value={fullName} onChange={e => setFullName(e.target.value)} maxLength={150} required disabled={!canManage} />
              </div>
              <div className="form-field">
                <label htmlFor="edit-emp-phone">رقم الهاتف</label>
                <input id="edit-emp-phone" value={phoneNumber} onChange={e => setPhoneNumber(e.target.value)} maxLength={30} disabled={!canManage} />
              </div>
              <div className="form-field">
                <label htmlFor="edit-emp-status">حالة التوظيف *</label>
                <select id="edit-emp-status" value={status} onChange={e => setStatus(e.target.value as Employee["status"])} disabled={!canManage}>
                  <option value="active">على رأس العمل</option>
                  <option value="suspended">موقوف مؤقتًا</option>
                  <option value="terminated">انتهت الخدمة</option>
                </select>
              </div>
              <div className="form-field">
                <label htmlFor="edit-emp-reason">ملاحظة / سبب التعديل</label>
                <input id="edit-emp-reason" value={profileReason} onChange={e => setProfileReason(e.target.value)} maxLength={500} placeholder="اختياري — يُحفظ في سجل المراجعة" disabled={!canManage} />
              </div>
            </div>
            {status !== "active" && (
              <p className="finance-reversal-warning">عند تحويل العامل إلى «موقوف» أو «انتهت الخدمة»، يتم إيقاف حساب دخوله تلقائيًا وإنهاء جلساته النشطة.</p>
            )}
            <div className="modal-actions">
              <button type="button" className="secondary-button" onClick={onClose} disabled={saving}>إغلاق</button>
              {canManage && <button type="submit" className="primary-button" disabled={saving}>{saving ? "جارٍ الحفظ..." : "حفظ التعديلات"}</button>}
            </div>
          </form>
        ) : (
          <div className="employee-form">
            {loading ? (
              <div className="table-message">جارٍ تحميل سياسات الأجر...</div>
            ) : (
              <>
                <div className="policy-history-header">
                  <strong>سجل سياسات الأجر المؤرخة</strong>
                  {canManage && (
                    <button type="button" className="secondary-button" onClick={() => setShowAddPolicy(v => !v)}>
                      <Plus size={15} /> {showAddPolicy ? "إخفاء النموذج" : "إضافة سياسة أجر جديدة"}
                    </button>
                  )}
                </div>

                {showAddPolicy && canManage && (
                  <form className="nested-policy-form" onSubmit={addSalaryPolicy}>
                    <div className="form-grid">
                      <div className="form-field">
                        <label>تاريخ السريان الجديد *</label>
                        <input type="date" value={effectiveFrom} min={employee.hireDate} onChange={e => setEffectiveFrom(e.target.value)} required />
                      </div>
                      <div className="form-field">
                        <label>نوع الأجر *</label>
                        <select value={wageType} onChange={e => {
                          const next = e.target.value as WageType;
                          setWageType(next);
                          if (next === "weekly") setPayCycle("weekly");
                          else if (next === "monthly") setPayCycle("monthly");
                        }}>
                          <option value="monthly">شهري</option>
                          <option value="weekly">أسبوعي ثابت</option>
                          <option value="daily">يومي</option>
                          <option value="hourly">بالساعة</option>
                        </select>
                      </div>
                      <div className="form-field">
                        <label>دورة القبض *</label>
                        <select value={payCycle} onChange={e => setPayCycle(e.target.value as EmployeePayCycle)}>
                          <option value="weekly">قبض أسبوعي</option>
                          <option value="biWeekly">قبض نصف شهري</option>
                          <option value="monthly">قبض شهري</option>
                        </select>
                      </div>
                      <div className="form-field">
                        <label>قيمة الأجر (ج.م) *</label>
                        <input type="number" min="0.01" step="0.01" value={salaryAmount} onChange={e => setSalaryAmount(e.target.value)} required />
                      </div>
                      {wageType === "monthly" && <div className="form-field"><label>مقسوم الشهر</label><input type="number" min="1" step="0.5" value={monthlyDayDivisor} onChange={e => setMonthlyDayDivisor(e.target.value)} /></div>}
                      {wageType === "weekly" && <div className="form-field"><label>أيام الأسبوع</label><input type="number" min="1" max="7" step="0.5" value={weeklyDayDivisor} onChange={e => setWeeklyDayDivisor(e.target.value)} /></div>}
                      <div className="form-field"><label>ساعات العمل اليومية</label><input type="number" min="0.25" step="0.25" value={dailyHours} onChange={e => setDailyHours(e.target.value)} /></div>
                      <div className="form-field"><label>خصم التأخير</label>
                        <select value={lateMode} onChange={e => setLateMode(e.target.value as SalaryRuleDetails["lateDeductionMode"])}>
                          <option value="recordOnly">تسجيل فقط</option><option value="perMinute">بالدقيقة</option><option value="perHour">بالساعة</option><option value="fixedAmount">مبلغ ثابت</option>
                        </select>
                      </div>
                      {lateMode !== "recordOnly" && <div className="form-field"><label>قيمة خصم التأخير</label><input type="number" min="0.01" step="0.01" value={lateRate} onChange={e => setLateRate(e.target.value)} required /></div>}
                      <div className="form-field"><label>دقائق السماح</label><input type="number" min="0" step="1" value={graceMinutes} onChange={e => setGraceMinutes(e.target.value)} /></div>
                      <div className="form-field"><label>خصم الغياب</label>
                        <select value={absenceMode} onChange={e => setAbsenceMode(e.target.value as SalaryRuleDetails["absenceDeductionMode"])}>
                          <option value="recordOnly">تسجيل فقط</option><option value="perScheduledDay">يوم مقرر</option><option value="fixedAmount">مبلغ ثابت</option>
                        </select>
                      </div>
                      {absenceMode === "fixedAmount" && <div className="form-field"><label>قيمة خصم الغياب</label><input type="number" min="0.01" step="0.01" value={absenceRate} onChange={e => setAbsenceRate(e.target.value)} required /></div>}
                      <div className="form-field"><label>طريقة الإضافي</label>
                        <select value={overtimeMode} onChange={e => setOvertimeMode(e.target.value as SalaryRuleDetails["overtimeMode"])}>
                          <option value="unpaid">بدون مقابل</option><option value="standardHourly">ساعة إضافي ثابتة</option><option value="multiplier">مضاعف الساعة</option><option value="fixedAmount">مبلغ ثابت</option>
                        </select>
                      </div>
                      {["standardHourly", "fixedAmount"].includes(overtimeMode) && <div className="form-field"><label>قيمة الإضافي</label><input type="number" min="0.01" step="0.01" value={overtimeRate} onChange={e => setOvertimeRate(e.target.value)} required /></div>}
                      {overtimeMode === "multiplier" && <div className="form-field"><label>معامل الإضافي</label><input type="number" min="0.01" step="0.01" value={overtimeMultiplier} onChange={e => setOvertimeMultiplier(e.target.value)} required /></div>}
                      <div className="form-field"><label>سبب التحديث</label><input value={policyReason} onChange={e => setPolicyReason(e.target.value)} maxLength={500} placeholder="مثال: زيادة سنوية أو تحويل لقبض أسبوعي" /></div>
                    </div>
                    <div className="policy-checkboxes" style={{ marginTop: 10 }}>
                      <label><input type="checkbox" checked={lunchIsPaid} onChange={e => setLunchIsPaid(e.target.checked)} /> الغداء مدفوع</label>
                      <label><input type="checkbox" checked={permissionIsPaid} onChange={e => setPermissionIsPaid(e.target.checked)} /> الاستئذان مدفوع</label>
                      <label><input type="checkbox" checked={requiresOvertimeApproval} onChange={e => setRequiresOvertimeApproval(e.target.checked)} /> الإضافي بموافقة مسبقة</label>
                    </div>
                    <div className="modal-actions">
                      <button type="button" className="secondary-button" onClick={() => setShowAddPolicy(false)} disabled={saving}>إلغاء</button>
                      <button type="submit" className="primary-button" disabled={saving}>{saving ? "جارٍ الحفظ..." : "حفظ السياسة الجديدة"}</button>
                    </div>
                  </form>
                )}

                <div className="table-wrap" style={{ marginTop: 12 }}>
                  <table className="employees-table">
                    <thead>
                      <tr><th>من</th><th>إلى</th><th>نوع الأجر</th><th>دورة القبض</th><th>القيمة</th><th>السماح</th></tr>
                    </thead>
                    <tbody>
                      {(details?.salaryRules ?? []).map((rule) => (
                        <tr key={rule.id}>
                          <td>{rule.effectiveFrom}</td>
                          <td>{rule.effectiveTo ?? "مستمرة"}</td>
                          <td>{WAGE_LABELS[rule.wageType]}</td>
                          <td><span className="cycle-badge">{CYCLE_LABELS[rule.payCycle]}</span></td>
                          <td className="finance-amount">{ruleAmountText(rule)}</td>
                          <td>{rule.graceMinutes} د</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>

                <div className="modal-actions">
                  <button type="button" className="secondary-button" onClick={onClose}>إغلاق</button>
                </div>
              </>
            )}
          </div>
        )}
      </section>
    </div>
  );
}
