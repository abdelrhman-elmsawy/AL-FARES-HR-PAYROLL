import { FormEvent, useCallback, useEffect, useState } from "react";
import { KeyRound, Plus, RefreshCw, Shield, X } from "lucide-react";
import { ApiError, apiRequest } from "./api";
import { formatCairoDate } from "./dateUtils";

type StaffUser = {
  id: string;
  username: string;
  role: string;
  isActive: boolean;
  createdAtUtc: string;
};

const ROLE_LABELS: Record<string, string> = {
  Manager: "مدير النظام",
  Accountant: "محاسب",
  Supervisor: "مشرف"
};

export default function StaffUsersPanel({ token }: { token: string }) {
  const [users, setUsers] = useState<StaffUser[]>([]);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [busyId, setBusyId] = useState("");
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");
  const [role, setRole] = useState<"Accountant" | "Supervisor" | "Manager">("Accountant");
  const [resetTarget, setResetTarget] = useState<StaffUser | null>(null);
  const [newPassword, setNewPassword] = useState("");

  const load = useCallback(async () => {
    setLoading(true);
    setError("");
    try {
      const data = await apiRequest<StaffUser[]>("/api/staff/users", token);
      setUsers(data);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تحميل حسابات فريق الإدارة.");
    } finally {
      setLoading(false);
    }
  }, [token]);

  useEffect(() => { void load(); }, [load]);

  async function createStaff(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setSaving(true);
    setError("");
    setNotice("");
    try {
      await apiRequest("/api/staff/users", token, {
        method: "POST",
        body: JSON.stringify({ username: username.trim(), password, role })
      });
      setUsername("");
      setPassword("");
      setNotice("تم إنشاء الحساب الإداري بنجاح.");
      await load();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر إنشاء الحساب الإداري.");
    } finally {
      setSaving(false);
    }
  }

  async function toggleStatus(user: StaffUser) {
    setBusyId(user.id);
    setError("");
    setNotice("");
    try {
      await apiRequest(`/api/staff/users/${user.id}/status`, token, {
        method: "POST",
        body: JSON.stringify({ isActive: !user.isActive })
      });
      setNotice(user.isActive ? `تم إيقاف حساب ${user.username}.` : `تم تفعيل حساب ${user.username}.`);
      await load();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تحديث حالة الحساب.");
    } finally {
      setBusyId("");
    }
  }

  async function resetPassword(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!resetTarget) return;
    setSaving(true);
    setError("");
    setNotice("");
    try {
      await apiRequest(`/api/staff/users/${resetTarget.id}/password`, token, {
        method: "POST",
        body: JSON.stringify({ newPassword })
      });
      setResetTarget(null);
      setNewPassword("");
      setNotice("تم تعيين كلمة مرور جديدة وإنهاء الجلسات السابقة للحساب.");
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تعيين كلمة المرور.");
    } finally {
      setSaving(false);
    }
  }

  return (
    <section className="panel account-security-panel" style={{ marginTop: 18 }}>
      <div className="panel-heading">
        <div>
          <h3>حسابات فريق الإدارة (المحاسبون والمشرفون)</h3>
          <p>أنشئ حسابات للمحاسبين والمشرفين بصلاحيات مضبوطة، أو أوقف أي حساب فورًا.</p>
        </div>
        <button type="button" className="secondary-button" onClick={() => void load()} disabled={loading}>
          <RefreshCw size={15} /> تحديث
        </button>
      </div>

      {error && <div className="inline-error" role="alert">{error}</div>}
      {notice && <div className="inline-success" role="status">{notice}</div>}

      <form className="payroll-create-form payroll-create-form-extended" onSubmit={createStaff} style={{ marginBottom: 16 }}>
        <div className="form-field">
          <label htmlFor="staff-username">اسم المستخدم *</label>
          <input id="staff-username" value={username} onChange={e => setUsername(e.target.value)} minLength={3} maxLength={256} required placeholder="accountant.1" />
        </div>
        <div className="form-field">
          <label htmlFor="staff-role">الصلاحية *</label>
          <select id="staff-role" value={role} onChange={e => setRole(e.target.value as typeof role)}>
            <option value="Accountant">محاسب (حساب رواتب + سُلف + دفعات)</option>
            <option value="Supervisor">مشرف (حضور + تعديل أوقات + استراحات)</option>
            <option value="Manager">مدير نظام (تحكم كامل)</option>
          </select>
        </div>
        <div className="form-field">
          <label htmlFor="staff-password">كلمة المرور (12+ حرفًا) *</label>
          <input id="staff-password" type="password" value={password} onChange={e => setPassword(e.target.value)} minLength={12} required placeholder="حروف كبيرة وصغيرة ورقم ورمز" />
        </div>
        <button type="submit" className="primary-button" disabled={saving}>
          <Plus size={15} /> {saving ? "جارٍ الإنشاء..." : "إضافة حساب"}
        </button>
      </form>

      {loading ? (
        <div className="table-message">جارٍ تحميل الحسابات...</div>
      ) : (
        <div className="table-wrap">
          <table className="employees-table">
            <thead>
              <tr><th>اسم المستخدم</th><th>الصلاحية</th><th>الحالة</th><th>تاريخ الإنشاء</th><th>إدارة</th></tr>
            </thead>
            <tbody>
              {users.map(user => (
                <tr key={user.id}>
                  <td><strong><Shield size={14} style={{ verticalAlign: "middle", marginLeft: 6 }} />{user.username}</strong></td>
                  <td><span className="cycle-badge">{ROLE_LABELS[user.role] ?? user.role}</span></td>
                  <td><span className={`employee-account-status ${user.isActive ? "" : "disabled"}`}>{user.isActive ? "مفعل" : "موقوف"}</span></td>
                  <td>{formatCairoDate(user.createdAtUtc)}</td>
                  <td>
                    <div className="employee-account-controls">
                      <button type="button" className="employee-account-button" onClick={() => { setResetTarget(user); setNewPassword(""); }}>
                        <KeyRound size={14} /> كلمة مرور جديدة
                      </button>
                      <button type="button" className="employee-account-button" disabled={busyId === user.id} onClick={() => void toggleStatus(user)}>
                        {busyId === user.id ? "جارٍ..." : user.isActive ? "إيقاف" : "تفعيل"}
                      </button>
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {resetTarget && (
        <div className="modal-backdrop" role="presentation">
          <section className="employee-modal finance-reversal-modal" role="dialog" aria-modal="true" aria-labelledby="reset-staff-pwd-title">
            <div className="modal-heading">
              <div><p className="eyebrow">{resetTarget.username}</p><h2 id="reset-staff-pwd-title">تعيين كلمة مرور جديدة</h2></div>
              <button type="button" className="icon-button" onClick={() => setResetTarget(null)} disabled={saving} aria-label="إغلاق"><X size={18} /></button>
            </div>
            <form className="employee-form" onSubmit={resetPassword}>
              <div className="form-field">
                <label htmlFor="staff-reset-pwd">كلمة المرور الجديدة *</label>
                <input id="staff-reset-pwd" type="password" value={newPassword} onChange={e => setNewPassword(e.target.value)} minLength={12} required />
              </div>
              <div className="modal-actions">
                <button type="button" className="secondary-button" onClick={() => setResetTarget(null)} disabled={saving}>إلغاء</button>
                <button type="submit" className="primary-button" disabled={saving}>{saving ? "جارٍ الحفظ..." : "حفظ كلمة المرور"}</button>
              </div>
            </form>
          </section>
        </div>
      )}
    </section>
  );
}
