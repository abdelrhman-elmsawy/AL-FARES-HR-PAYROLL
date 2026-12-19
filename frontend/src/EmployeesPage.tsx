import { FormEvent, useCallback, useEffect, useState } from "react";
import { CalendarDays, KeyRound, Plus, RefreshCw, Search, UserRound, Users, X } from "lucide-react";
import { apiRequest, ApiError, Employee } from "./api";

type EmployeesPageProps = {
  token: string;
  canManage: boolean;
};

type FormState = {
  employeeCode: string;
  fullName: string;
  phoneNumber: string;
  hireDate: string;
  effectiveFrom: string;
  wageType: "monthly" | "daily" | "hourly";
  salaryAmount: string;
  monthlyDayDivisor: string;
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

const today = new Date().toISOString().slice(0, 10);

const initialForm: FormState = {
  employeeCode: "",
  fullName: "",
  phoneNumber: "",
  hireDate: today,
  effectiveFrom: today,
  wageType: "monthly",
  salaryAmount: "",
  monthlyDayDivisor: "26",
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

function statusLabel(status: Employee["status"]) {
  if (status === "active") return "على رأس العمل";
  if (status === "suspended") return "موقوف";
  return "انتهت الخدمة";
}

export default function EmployeesPage({ token, canManage }: EmployeesPageProps) {
  const [employees, setEmployees] = useState<Employee[]>([]);
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState("");
  const [search, setSearch] = useState("");
  const [showCreate, setShowCreate] = useState(false);
  const [accountEmployee, setAccountEmployee] = useState<Employee | null>(null);
  const [passwordEmployee, setPasswordEmployee] = useState<Employee | null>(null);
  const [accountActionEmployeeId, setAccountActionEmployeeId] = useState<string | null>(null);
  const [actionError, setActionError] = useState("");
  const [notice, setNotice] = useState("");

  const loadEmployees = useCallback(async () => {
    setLoading(true);
    setLoadError("");
    try {
      const data = await apiRequest<Employee[]>("/api/employees", token);
      setEmployees(data);
    } catch (error) {
      setLoadError(error instanceof ApiError ? error.message : "تعذر تحميل قائمة العاملين.");
    } finally {
      setLoading(false);
    }
  }, [token]);

  useEffect(() => {
    void loadEmployees();
  }, [loadEmployees]);

  async function updateAccountStatus(employee: Employee, isActive: boolean) {
    setAccountActionEmployeeId(employee.id);
    setActionError("");
    setNotice("");
    try {
      await apiRequest<void>(
        `/api/employees/${employee.id}/account/status`,
        token,
        { method: "POST", body: JSON.stringify({ isActive }) }
      );
      setNotice(isActive
        ? `تم تفعيل حساب الدخول للعامل ${employee.fullName}.`
        : `تم إيقاف حساب الدخول للعامل ${employee.fullName} وإنهاء جلساته الحالية.`);
      await loadEmployees();
    } catch (error) {
      setActionError(error instanceof ApiError ? error.message : "تعذر تحديث حالة حساب العامل.");
    } finally {
      setAccountActionEmployeeId(null);
    }
  }

  const filtered = employees.filter((employee) =>
    [employee.fullName, employee.employeeCode, employee.phoneNumber ?? ""]
      .some((value) => value.toLowerCase().includes(search.trim().toLowerCase()))
  );

  return (
    <>
      <div className="employees-intro">
        <div>
          <p className="eyebrow">الموارد البشرية</p>
          <h2>إدارة العاملين</h2>
          <p className="muted">ملفات العاملين وأنظمة الأجور المعتمدة داخل الشركة.</p>
        </div>
        <div className="employee-actions">
          <button type="button" className="secondary-button" onClick={() => void loadEmployees()} disabled={loading}>
            <RefreshCw size={16} /> تحديث
          </button>
          {canManage && <button type="button" className="primary-button" onClick={() => setShowCreate(true)}>
            <Plus size={17} /> إضافة عامل
          </button>}
        </div>
      </div>

      {notice && <div className="inline-success" role="status">{notice}</div>}

      <section className="panel employees-panel">
        <div className="employees-toolbar">
          <div className="employees-count">
            <div className="employees-count-icon"><Users size={19} /></div>
            <div><strong>{employees.length}</strong><span>إجمالي العاملين المسجلين</span></div>
          </div>
          <label className="employees-search">
            <Search size={16} />
            <input value={search} onChange={(event) => setSearch(event.target.value)} placeholder="ابحث بالاسم أو الكود أو الهاتف..." />
          </label>
        </div>

        {loadError && <div className="inline-error" role="alert">{loadError}</div>}
        {actionError && <div className="inline-error" role="alert">{actionError}</div>}

        {loading ? (
          <div className="table-message">جارٍ تحميل بيانات العاملين...</div>
        ) : filtered.length === 0 ? (
          <div className="employees-empty">
            <div className="employees-empty-icon"><UserRound size={26} /></div>
            <strong>{employees.length === 0 ? "لا يوجد عمال مسجلون حتى الآن" : "لا توجد نتائج مطابقة للبحث"}</strong>
            <p>{employees.length === 0 ? "ابدأ بإضافة أول عامل، وحدد نظام أجره وتاريخ سريان السياسة." : "جرّب البحث باستخدام اسم أو كود مختلف."}</p>
            {employees.length === 0 && canManage && <button className="primary-button" onClick={() => setShowCreate(true)}><Plus size={17} /> إضافة أول عامل</button>}
          </div>
        ) : (
          <div className="table-wrap">
            <table className="employees-table">
              <thead><tr><th>العامل</th><th>الكود الوظيفي</th><th>رقم الهاتف</th><th>تاريخ التعيين</th><th>الحالة</th>{canManage && <th>حساب الدخول</th>}</tr></thead>
              <tbody>
                {filtered.map((employee) => (
                  <tr key={employee.id}>
                    <td><div className="employee-name"><span><UserRound size={16} /></span><strong>{employee.fullName}</strong></div></td>
                    <td><span className="employee-code">{employee.employeeCode}</span></td>
                    <td>{employee.phoneNumber || "—"}</td>
                    <td><span className="date-cell"><CalendarDays size={14} />{employee.hireDate}</span></td>
                    <td><span className={`employee-status ${employee.status}`}>{statusLabel(employee.status)}</span></td>
                    {canManage && <td>
                      {employee.hasLoginAccount
                        ? <div className="employee-account-controls">
                            <span className={`employee-account-status ${employee.loginAccountActive ? "" : "disabled"}`}>
                              {employee.loginAccountActive ? "حساب مفعل" : "حساب موقوف"}
                            </span>
                            <button type="button" className="employee-account-button"
                              onClick={() => { setActionError(""); setPasswordEmployee(employee); }}>
                              <KeyRound size={14} /> تعيين كلمة مرور
                            </button>
                            <button type="button" className="employee-account-button"
                              disabled={accountActionEmployeeId === employee.id}
                              onClick={() => void updateAccountStatus(employee, !employee.loginAccountActive)}>
                              {accountActionEmployeeId === employee.id
                                ? "جارٍ التحديث..."
                                : employee.loginAccountActive ? "إيقاف الحساب" : "تفعيل الحساب"}
                            </button>
                          </div>
                        : employee.status === "active"
                          ? <button type="button" className="employee-account-button"
                              onClick={() => { setNotice(""); setAccountEmployee(employee); }}>
                              <KeyRound size={14} /> إنشاء حساب دخول
                            </button>
                          : <span className="muted-action">غير متاح</span>}
                    </td>}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>

      {showCreate && <CreateEmployeeModal
        token={token}
        onClose={() => setShowCreate(false)}
        onCreated={async () => { setShowCreate(false); await loadEmployees(); }}
      />}
      {accountEmployee && <CreateEmployeeAccountModal
        token={token}
        employee={accountEmployee}
        onClose={() => setAccountEmployee(null)}
        onCreated={async () => {
          const employeeName = accountEmployee.fullName;
          setAccountEmployee(null);
          setNotice("تم إنشاء حساب الدخول للعامل " + employeeName + ". سلّمه بيانات الدخول عبر وسيلة آمنة.");
          await loadEmployees();
        }}
      />}
      {passwordEmployee && <ResetEmployeeAccountPasswordModal
        token={token}
        employee={passwordEmployee}
        onClose={() => setPasswordEmployee(null)}
        onUpdated={async () => {
          const employeeName = passwordEmployee.fullName;
          setPasswordEmployee(null);
          setNotice("تم تغيير كلمة مرور حساب " + employeeName + " وإنهاء جلساته السابقة. سلّم كلمة المرور الجديدة بشكل آمن.");
          await loadEmployees();
        }}
      />}
    </>
  );
}

function CreateEmployeeModal({ token, onClose, onCreated }: {
  token: string;
  onClose: () => void;
  onCreated: () => Promise<void>;
}) {
  const [form, setForm] = useState<FormState>(initialForm);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");

  function update<K extends keyof FormState>(key: K, value: FormState[K]) {
    setForm((current) => ({ ...current, [key]: value }));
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
      monthlySalary: form.wageType === "monthly" ? salary : null,
      dailyRate: form.wageType === "daily" ? salary : null,
      hourlyRate: form.wageType === "hourly" ? salary : null,
      monthlyDayDivisor: numberOrNull(form.monthlyDayDivisor),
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

          <div className="form-section-title">نظام الأجر</div>
          <div className="form-grid">
            <div className="form-field"><label>نوع الأجر *</label>
              <select value={form.wageType} onChange={(e) => update("wageType", e.target.value as FormState["wageType"])}>
                <option value="monthly">شهري</option><option value="daily">يومي</option><option value="hourly">بالساعة</option>
              </select>
            </div>
            <div className="form-field"><label>{form.wageType === "monthly" ? "الراتب الشهري (ج.م) *" : form.wageType === "daily" ? "قيمة اليومية (ج.م) *" : "قيمة الساعة (ج.م) *"}</label>
              <input type="number" min="0.01" step="0.01" value={form.salaryAmount} onChange={(e) => update("salaryAmount", e.target.value)} required />
            </div>
            <div className="form-field"><label>تاريخ سريان سياسة الأجر *</label><input type="date" value={form.effectiveFrom} onChange={(e) => update("effectiveFrom", e.target.value)} required /></div>
            {form.wageType === "monthly" && <div className="form-field"><label>مقسوم الراتب على كام يوم؟</label><input type="number" min="1" step="0.5" value={form.monthlyDayDivisor} onChange={(e) => update("monthlyDayDivisor", e.target.value)} /></div>}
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


function CreateEmployeeAccountModal({ token, employee, onClose, onCreated }: {
  token: string;
  employee: Employee;
  onClose: () => void;
  onCreated: () => Promise<void>;
}) {
  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setSaving(true);
    setError("");
    try {
      await apiRequest<{ id: string; username: string }>(
        "/api/employees/" + employee.id + "/account",
        token,
        { method: "POST", body: JSON.stringify({ username: username.trim(), password }) }
      );
      await onCreated();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر إنشاء حساب دخول العامل.");
    } finally {
      setSaving(false);
    }
  }

  return (
    <div className="modal-backdrop" role="presentation"
      onMouseDown={event => { if (event.target === event.currentTarget && !saving) onClose(); }}>
      <section className="employee-modal employee-account-modal" role="dialog" aria-modal="true" aria-labelledby="employee-account-title">
        <div className="modal-heading">
          <div><span className="eyebrow">بوابة العامل الشخصية</span><h2 id="employee-account-title">إنشاء حساب دخول</h2></div>
          <button type="button" className="icon-button" onClick={onClose} disabled={saving} aria-label="إغلاق"><X size={18} /></button>
        </div>
        <form className="employee-form" onSubmit={submit}>
          <div className="employee-account-summary">
            <strong>{employee.fullName}</strong>
            <span>كود العامل: {employee.employeeCode}</span>
          </div>
          <div className="form-field">
            <label htmlFor="employee-account-username">اسم المستخدم *</label>
            <input id="employee-account-username" value={username}
              onChange={event => setUsername(event.target.value)} minLength={3} maxLength={256}
              autoComplete="off" required />
            <small>استخدم حروفًا إنجليزية أو أرقامًا، ويمكن استخدام النقطة والشرطة.</small>
          </div>
          <div className="form-field">
            <label htmlFor="employee-account-password">كلمة المرور المبدئية *</label>
            <input id="employee-account-password" type="password" value={password}
              onChange={event => setPassword(event.target.value)} minLength={12}
              autoComplete="new-password" required />
            <small>12 حرفًا على الأقل، مع حرف كبير وصغير ورقم ورمز خاص.</small>
          </div>
          <p className="employee-account-security">الحساب مرتبط بهذا الملف الوظيفي ولا يمكنه الاطلاع إلا على قسائم راتبه. سلّم بيانات الدخول للعامل بشكل آمن، ويمكنه تغيير كلمة المرور بعد تسجيل الدخول.</p>
          {error && <div className="inline-error" role="alert">{error}</div>}
          <div className="modal-actions">
            <button type="button" className="secondary-button" onClick={onClose} disabled={saving}>إلغاء</button>
            <button type="submit" className="primary-button" disabled={saving}>
              {saving ? "جارٍ إنشاء الحساب..." : "إنشاء حساب العامل"}
            </button>
          </div>
        </form>
      </section>
    </div>
  );
}


function ResetEmployeeAccountPasswordModal({ token, employee, onClose, onUpdated }: {
  token: string;
  employee: Employee;
  onClose: () => void;
  onUpdated: () => Promise<void>;
}) {
  const [newPassword, setNewPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setError("");
    if (newPassword !== confirmPassword) {
      setError("كلمتا المرور غير متطابقتين.");
      return;
    }

    setSaving(true);
    try {
      await apiRequest<void>(
        `/api/employees/${employee.id}/account/password`,
        token,
        { method: "POST", body: JSON.stringify({ newPassword }) }
      );
      await onUpdated();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تغيير كلمة مرور حساب العامل.");
    } finally {
      setSaving(false);
    }
  }

  return (
    <div className="modal-backdrop" role="presentation"
      onMouseDown={event => { if (event.target === event.currentTarget && !saving) onClose(); }}>
      <section className="employee-modal employee-account-modal" role="dialog" aria-modal="true" aria-labelledby="employee-reset-password-title">
        <div className="modal-heading">
          <div><span className="eyebrow">إدارة حساب العامل</span><h2 id="employee-reset-password-title">إعادة تعيين كلمة المرور</h2></div>
          <button type="button" className="icon-button" onClick={onClose} disabled={saving} aria-label="إغلاق"><X size={18} /></button>
        </div>
        <form className="employee-form" onSubmit={submit}>
          <div className="employee-account-summary">
            <strong>{employee.fullName}</strong>
            <span>كود العامل: {employee.employeeCode}</span>
          </div>
          <div className="form-field">
            <label htmlFor="employee-reset-password">كلمة المرور الجديدة *</label>
            <input id="employee-reset-password" type="password" value={newPassword}
              onChange={event => setNewPassword(event.target.value)} minLength={12}
              autoComplete="new-password" required />
            <small>12 حرفًا على الأقل، مع حرف كبير وصغير ورقم ورمز خاص.</small>
          </div>
          <div className="form-field">
            <label htmlFor="employee-reset-password-confirm">تأكيد كلمة المرور *</label>
            <input id="employee-reset-password-confirm" type="password" value={confirmPassword}
              onChange={event => setConfirmPassword(event.target.value)} minLength={12}
              autoComplete="new-password" required />
          </div>
          <p className="employee-account-security">لن يتم حفظ كلمة المرور في سجل التدقيق. سيُطلب من العامل استخدام كلمة المرور الجديدة، وستنتهي جميع الجلسات السابقة فورًا.</p>
          {error && <div className="inline-error" role="alert">{error}</div>}
          <div className="modal-actions">
            <button type="button" className="secondary-button" onClick={onClose} disabled={saving}>إلغاء</button>
            <button type="submit" className="primary-button" disabled={saving}>
              {saving ? "جارٍ تغيير كلمة المرور..." : "تأكيد إعادة التعيين"}
            </button>
          </div>
        </form>
      </section>
    </div>
  );
}
