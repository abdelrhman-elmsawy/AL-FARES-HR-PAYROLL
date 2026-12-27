import { FormEvent, useState } from "react";
import { X } from "lucide-react";
import { ApiError, Employee, apiRequest } from "../api";

export function CreateEmployeeAccountModal({ token, employee, onClose, onCreated }: {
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

export function ResetEmployeeAccountPasswordModal({ token, employee, onClose, onUpdated }: {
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
