import { FormEvent, useCallback, useEffect, useState } from "react";
import { FileText, KeyRound, LockKeyhole, Printer, RefreshCw, X } from "lucide-react";
import { ApiError, apiRequest } from "./api";

type PayrollStatus = "approved" | "partiallyPaid" | "paid";
type PayrollLineType =
  | "baseWage" | "overtime" | "bonus" | "lateDeduction" | "absenceDeduction"
  | "permissionDeduction" | "advanceSettlement" | "withdrawal" | "otherDeduction" | "adjustment";
type Direction = "addsToEmployeeBalance" | "reducesEmployeeBalance";

type PayslipLine = {
  id: string;
  type: PayrollLineType;
  direction: Direction;
  amount: number;
  description: string;
};

type PayslipPayment = {
  id: string;
  amount: number;
  paidAtUtc: string;
  paymentMethod: string;
  referenceNumber: string | null;
};

type EmployeePayslip = {
  id: string;
  startsOn: string;
  endsOn: string;
  status: PayrollStatus;
  employeeCode: string;
  employeeName: string;
  grossEarnings: number;
  totalDeductions: number;
  netPayable: number;
  paidAmount: number;
  balanceDue: number;
  lines: PayslipLine[];
  payments: PayslipPayment[];
};

const STATUS_LABELS: Record<PayrollStatus, string> = {
  approved: "معتمدة",
  partiallyPaid: "مدفوعة جزئيًا",
  paid: "مدفوعة"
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

function money(value: number) {
  return value.toLocaleString("ar-EG", { minimumFractionDigits: 2, maximumFractionDigits: 2 }) + " ج.م";
}

function formatDate(value: string) {
  const [year, month, day] = value.slice(0, 10).split("-").map(Number);
  return new Intl.DateTimeFormat("ar-EG", { year: "numeric", month: "short", day: "numeric" })
    .format(new Date(year, month - 1, day));
}

function formatDateTime(value: string) {
  return new Intl.DateTimeFormat("ar-EG", {
    timeZone: "Africa/Cairo", dateStyle: "medium", timeStyle: "short"
  }).format(new Date(value));
}

function paymentMethodLabel(value: string) {
  const normalized = value.trim().toLowerCase().replace(/\s+/g, "");
  const labels: Record<string, string> = {
    cash: "نقدي", banktransfer: "تحويل بنكي",
    mobilewallet: "محفظة إلكترونية", cheque: "شيك", other: "أخرى"
  };
  return labels[normalized] ?? value;
}

export default function EmployeePayslipsPage({ token }: { token: string }) {
  const [payslips, setPayslips] = useState<EmployeePayslip[]>([]);
  const [selected, setSelected] = useState<EmployeePayslip | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [showPasswordForm, setShowPasswordForm] = useState(false);
  const [currentPassword, setCurrentPassword] = useState("");
  const [newPassword, setNewPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");
  const [passwordSaving, setPasswordSaving] = useState(false);
  const [passwordMessage, setPasswordMessage] = useState("");
  const [passwordSuccess, setPasswordSuccess] = useState(false);

  const loadPayslips = useCallback(async () => {
    setLoading(true);
    setError("");
    try {
      const data = await apiRequest<EmployeePayslip[]>("/api/payroll/me/payslips", token);
      setPayslips(data);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تحميل قسائم راتبك.");
    } finally {
      setLoading(false);
    }
  }, [token]);

  useEffect(() => { void loadPayslips(); }, [loadPayslips]);
  useEffect(() => {
    if (selected) document.body.classList.add("employee-payslip-print-mode");
    else document.body.classList.remove("employee-payslip-print-mode");
    return () => document.body.classList.remove("employee-payslip-print-mode");
  }, [selected]);

  async function changePassword(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setPasswordMessage("");
    setPasswordSuccess(false);
    if (newPassword !== confirmPassword) {
      setPasswordMessage("تأكيد كلمة المرور الجديدة غير مطابق.");
      return;
    }
    if (currentPassword === newPassword) {
      setPasswordMessage("اختر كلمة مرور مختلفة عن الحالية.");
      return;
    }

    setPasswordSaving(true);
    try {
      await apiRequest<void>("/api/auth/change-password", token, {
        method: "POST",
        body: JSON.stringify({ currentPassword, newPassword })
      });
      setPasswordMessage("تم تغيير كلمة المرور بنجاح. استخدم كلمة المرور الجديدة في تسجيل الدخول القادم.");
      setPasswordSuccess(true);
      setCurrentPassword("");
      setNewPassword("");
      setConfirmPassword("");
      setShowPasswordForm(false);
    } catch (err) {
      setPasswordMessage(err instanceof ApiError ? err.message : "تعذر تغيير كلمة المرور.");
    } finally {
      setPasswordSaving(false);
    }
  }

  return (
    <>
      <div className="employee-payslips-intro">
        <div>
          <p className="eyebrow">حساب العامل</p>
          <h2>قسائم راتبي</h2>
          <p className="muted">هنا تظهر قسائم الراتب الخاصة بحسابك فقط، بعد اعتماد فترة الرواتب.</p>
        </div>
        <div className="employee-payslips-actions">
          <button type="button" className="secondary-button" onClick={() => void loadPayslips()} disabled={loading}>
            <RefreshCw size={15} /> تحديث
          </button>
          <button type="button" className="secondary-button" onClick={() => {
            setPasswordMessage(""); setPasswordSuccess(false); setShowPasswordForm(true);
          }}>
            <KeyRound size={15} /> تغيير كلمة المرور
          </button>
        </div>
      </div>

      {error && <div className="inline-error" role="alert">{error}</div>}
      {passwordMessage && passwordSuccess && <div className="inline-success" role="status">{passwordMessage}</div>}
      {loading ? (
        <div className="table-message">جارٍ تحميل قسائم الراتب...</div>
      ) : payslips.length === 0 ? (
        <section className="panel employee-payslips-empty">
          <div className="employee-payslips-empty-icon"><FileText size={25} /></div>
          <strong>لا توجد قسائم راتب متاحة حتى الآن</strong>
          <p>ستظهر قسيمة الفترة هنا بعد اعتمادها من الإدارة.</p>
        </section>
      ) : (
        <section className="panel employee-payslips-panel">
          <div className="finance-ledger-toolbar">
            <div><h3>سجل قسائم الراتب</h3><p>{payslips.length.toLocaleString("ar-EG")} قسيمة متاحة لحسابك</p></div>
          </div>
          <div className="table-wrap">
            <table className="leave-table employee-payslips-table">
              <thead><tr><th>فترة الراتب</th><th>صافي المستحق</th><th>المدفوع</th><th>المتبقي</th><th>الحالة</th><th>القسيمة</th></tr></thead>
              <tbody>
                {payslips.map(payslip => (
                  <tr key={payslip.id}>
                    <td><strong>{formatDate(payslip.startsOn)} – {formatDate(payslip.endsOn)}</strong></td>
                    <td className="finance-amount">{money(payslip.netPayable)}</td>
                    <td>{money(payslip.paidAmount)}</td>
                    <td className={payslip.balanceDue > 0 ? "payroll-balance-due" : "payroll-balance-settled"}>{money(payslip.balanceDue)}</td>
                    <td><span className={"leave-status payroll-status " + payslip.status}>{STATUS_LABELS[payslip.status]}</span></td>
                    <td><button type="button" className="payroll-payslip-button" onClick={() => setSelected(payslip)}>
                      <FileText size={14} /> عرض القسيمة
                    </button></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </section>
      )}

      {selected && (
        <div className="employee-payslip-preview-backdrop" role="presentation">
          <div className="payslip-preview-toolbar">
            <p>قسيمة راتب {selected.employeeName} · يمكنك الطباعة أو الحفظ بصيغة PDF.</p>
            <div>
              <button type="button" className="primary-button" onClick={() => window.print()}>
                <Printer size={15} /> طباعة / حفظ PDF
              </button>
              <button type="button" className="secondary-button" onClick={() => setSelected(null)}>
                <X size={15} /> إغلاق
              </button>
            </div>
          </div>
          <article className="payslip-print-document employee-own-payslip-document" dir="rtl">
            <header className="payslip-print-header">
              <div className="payslip-brand">
                <img src="/brand/logo.svg" alt="شعار شركة الفارس" />
                <div><strong>الفارس</strong><span>للتجارة واستيراد الأدوات المنزلية</span></div>
              </div>
              <div className="payslip-title"><h2>قسيمة راتب</h2><p>نسخة خاصة بالعامل</p></div>
            </header>
            <section className="payslip-identity-grid">
              <div><span>اسم العامل</span><strong>{selected.employeeName}</strong></div>
              <div><span>كود العامل</span><strong>{selected.employeeCode}</strong></div>
              <div><span>فترة الاستحقاق</span><strong>{formatDate(selected.startsOn)} – {formatDate(selected.endsOn)}</strong></div>
              <div><span>حالة الفترة</span><strong>{STATUS_LABELS[selected.status]}</strong></div>
            </section>
            <section className="payslip-section">
              <h3>تفاصيل الأجر والخصومات</h3>
              <div className="payslip-lines-table">
                <div className="payslip-line-heading"><span>البيان</span><span>القيمة</span></div>
                {selected.lines.filter(line => line.direction === "addsToEmployeeBalance").map(line => (
                  <div className="payslip-line-row" key={line.id}>
                    <span><strong>{LINE_LABELS[line.type]}</strong><small>{line.description}</small></span><b>{money(line.amount)}</b>
                  </div>
                ))}
                <div className="payslip-line-row payslip-line-total"><strong>إجمالي الأجور والإضافات</strong><b>{money(selected.grossEarnings)}</b></div>
                {selected.lines.filter(line => line.direction === "reducesEmployeeBalance").map(line => (
                  <div className="payslip-line-row" key={line.id}>
                    <span><strong>{LINE_LABELS[line.type]}</strong><small>{line.description}</small></span><b className="payslip-deduction">{money(line.amount)}</b>
                  </div>
                ))}
                <div className="payslip-line-row payslip-line-total"><strong>إجمالي الخصومات</strong><b>{money(selected.totalDeductions)}</b></div>
              </div>
            </section>
            <section className="payslip-balance-grid">
              <div><span>صافي المستحق</span><strong>{money(selected.netPayable)}</strong></div>
              <div><span>إجمالي المدفوع</span><strong>{money(selected.paidAmount)}</strong></div>
              <div><span>الرصيد المتبقي</span><strong>{money(selected.balanceDue)}</strong></div>
            </section>
            <section className="payslip-section">
              <h3>سجل الدفعات</h3>
              {selected.payments.length === 0 ? <p className="payslip-empty">لم يتم تسجيل دفعات لهذه القسيمة حتى الآن.</p> : (
                <div className="payslip-lines-table">
                  <div className="payslip-payment-heading"><span>تاريخ الصرف</span><span>طريقة الدفع</span><span>المرجع</span><span>المبلغ</span></div>
                  {selected.payments.map(payment => (
                    <div className="payslip-payment-row" key={payment.id}>
                      <span>{formatDateTime(payment.paidAtUtc)}</span>
                      <span>{paymentMethodLabel(payment.paymentMethod)}</span>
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
              <small>تم إنشاء هذه القسيمة من نظام شركة الفارس.</small>
            </footer>
          </article>
        </div>
      )}

      {showPasswordForm && (
        <div className="modal-backdrop" role="presentation"
          onMouseDown={event => { if (event.target === event.currentTarget && !passwordSaving) setShowPasswordForm(false); }}>
          <section className="employee-modal employee-change-password-modal" role="dialog" aria-modal="true" aria-labelledby="employee-change-password-title">
            <div className="modal-heading">
              <div><span className="eyebrow">حماية الحساب</span><h2 id="employee-change-password-title">تغيير كلمة المرور</h2></div>
              <button type="button" className="icon-button" onClick={() => setShowPasswordForm(false)} disabled={passwordSaving} aria-label="إغلاق"><X size={18} /></button>
            </div>
            <form className="employee-form" onSubmit={changePassword}>
              <div className="form-field"><label htmlFor="current-password">كلمة المرور الحالية *</label>
                <input id="current-password" type="password" value={currentPassword}
                  onChange={event => setCurrentPassword(event.target.value)} autoComplete="current-password" required /></div>
              <div className="form-field"><label htmlFor="new-password">كلمة المرور الجديدة *</label>
                <input id="new-password" type="password" value={newPassword}
                  onChange={event => setNewPassword(event.target.value)} minLength={12}
                  autoComplete="new-password" required /></div>
              <div className="form-field"><label htmlFor="confirm-password">تأكيد كلمة المرور الجديدة *</label>
                <input id="confirm-password" type="password" value={confirmPassword}
                  onChange={event => setConfirmPassword(event.target.value)} minLength={12}
                  autoComplete="new-password" required /></div>
              <p className="employee-change-password-note">استخدم 12 حرفًا على الأقل، مع حرف كبير وصغير ورقم ورمز خاص.</p>
              {passwordMessage && !passwordSuccess && <div className="inline-error" role="alert">{passwordMessage}</div>}
              <div className="modal-actions">
                <button type="button" className="secondary-button" onClick={() => setShowPasswordForm(false)} disabled={passwordSaving}>إلغاء</button>
                <button type="submit" className="primary-button" disabled={passwordSaving}>
                  <LockKeyhole size={15} /> {passwordSaving ? "جارٍ التغيير..." : "حفظ كلمة المرور"}
                </button>
              </div>
            </form>
          </section>
        </div>
      )}
    </>
  );
}
