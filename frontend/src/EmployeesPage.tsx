import { useCallback, useEffect, useState } from "react";
import { CalendarDays, Edit3, KeyRound, Plus, RefreshCw, Search, UserRound, Users } from "lucide-react";
import { apiRequest, ApiError, Employee, EmployeePayCycle, WageType } from "./api";
import { CreateEmployeeModal } from "./employees/CreateEmployeeModal";
import { CreateEmployeeAccountModal, ResetEmployeeAccountPasswordModal } from "./employees/EmployeeAccountModals";
import { EmployeeProfileModal } from "./employees/EmployeeProfileModal";

type EmployeesPageProps = {
  token: string;
  canManage: boolean;
  canViewSalaryPolicies?: boolean;
};

function statusLabel(status: Employee["status"]) {
  if (status === "active") return "على رأس العمل";
  if (status === "suspended") return "موقوف";
  return "انتهت الخدمة";
}

const wageLabels: Record<WageType, string> = {
  monthly: "شهري",
  weekly: "أسبوعي",
  daily: "يومي",
  hourly: "بالساعة"
};

const cycleLabels: Record<EmployeePayCycle, string> = {
  monthly: "قبض شهري",
  weekly: "قبض أسبوعي",
  biWeekly: "نصف شهري"
};

export default function EmployeesPage({ token, canManage, canViewSalaryPolicies = false }: EmployeesPageProps) {
  const [employees, setEmployees] = useState<Employee[]>([]);
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState("");
  const [search, setSearch] = useState("");
  const [showCreate, setShowCreate] = useState(false);
  const [profileEmployee, setProfileEmployee] = useState<Employee | null>(null);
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

  const canOpenProfile = canManage || canViewSalaryPolicies;

  return (
    <>
      <div className="employees-intro">
        <div>
          <p className="eyebrow">الموارد البشرية</p>
          <h2>إدارة العاملين</h2>
          <p className="muted">ملفات العاملين وأنظمة الأجور ودورات القبض الأسبوعية والشهرية داخل الشركة.</p>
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
            <p>{employees.length === 0 ? "ابدأ بإضافة أول عامل، وحدد نظام أجره ودورة قبضه." : "جرّب البحث باستخدام اسم أو كود مختلف."}</p>
            {employees.length === 0 && canManage && <button className="primary-button" onClick={() => setShowCreate(true)}><Plus size={17} /> إضافة أول عامل</button>}
          </div>
        ) : (
          <div className="table-wrap">
            <table className="employees-table">
              <thead>
                <tr>
                  <th>العامل</th>
                  <th>الكود الوظيفي</th>
                  <th>الأجر والقبض</th>
                  <th>تاريخ التعيين</th>
                  <th>الحالة</th>
                  {canOpenProfile && <th>الملف</th>}
                  {canManage && <th>حساب الدخول</th>}
                </tr>
              </thead>
              <tbody>
                {filtered.map((employee) => (
                  <tr key={employee.id}>
                    <td>
                      <div className="employee-name">
                        <span><UserRound size={16} /></span>
                        <div>
                          <strong>{employee.fullName}</strong>
                          {employee.phoneNumber && <small>{employee.phoneNumber}</small>}
                        </div>
                      </div>
                    </td>
                    <td><span className="employee-code">{employee.employeeCode}</span></td>
                    <td>
                      <div className="employee-wage-badges">
                        {employee.currentWageType && <span className="wage-badge">{wageLabels[employee.currentWageType]}</span>}
                        {employee.currentPayCycle && <span className="cycle-badge">{cycleLabels[employee.currentPayCycle]}</span>}
                        {!employee.currentWageType && <span className="muted-action">—</span>}
                      </div>
                    </td>
                    <td><span className="date-cell"><CalendarDays size={14} />{employee.hireDate}</span></td>
                    <td><span className={`employee-status ${employee.status}`}>{statusLabel(employee.status)}</span></td>
                    {canOpenProfile && (
                      <td>
                        <button
                          type="button"
                          className="employee-account-button"
                          onClick={() => { setActionError(""); setProfileEmployee(employee); }}
                        >
                          <Edit3 size={14} /> {canManage ? "ملف وسياسة الأجر" : "عرض السياسات"}
                        </button>
                      </td>
                    )}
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
      {profileEmployee && <EmployeeProfileModal
        token={token}
        employee={profileEmployee}
        canManage={canManage}
        onClose={() => setProfileEmployee(null)}
        onUpdated={async (msg) => {
          setProfileEmployee(null);
          setNotice(msg);
          await loadEmployees();
        }}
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
