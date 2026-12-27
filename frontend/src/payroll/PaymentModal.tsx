import { FormEvent } from "react";
import { X } from "lucide-react";
import { PAYMENT_METHODS, PaymentMethod, PayrollItem, money } from "./types";

export function PaymentModal({
  item,
  amount,
  method,
  reference,
  saving,
  onAmountChange,
  onMethodChange,
  onReferenceChange,
  onClose,
  onSubmit
}: {
  item: PayrollItem;
  amount: string;
  method: PaymentMethod;
  reference: string;
  saving: boolean;
  onAmountChange: (value: string) => void;
  onMethodChange: (value: PaymentMethod) => void;
  onReferenceChange: (value: string) => void;
  onClose: () => void;
  onSubmit: (event: FormEvent<HTMLFormElement>) => void;
}) {
  return (
    <div className="modal-backdrop" role="presentation">
      <section className="employee-modal payroll-payment-modal" role="dialog" aria-modal="true" aria-labelledby="payroll-payment-title">
        <div className="modal-heading">
          <div><p className="eyebrow">صرف المستحقات</p><h2 id="payroll-payment-title">تسجيل دفعة للعامل</h2></div>
          <button type="button" className="icon-button" onClick={onClose} aria-label="إغلاق" disabled={saving}><X size={18} /></button>
        </div>
        <form className="employee-form" onSubmit={onSubmit}>
          <div className="payroll-payment-employee">
            <strong>{item.employeeName}</strong>
            <span>{item.employeeCode}</span>
            <small>المستحق المتبقي: {money(item.balanceDue)}</small>
          </div>
          <div className="form-field">
            <label htmlFor="payroll-payment-amount">قيمة الدفعة بالجنيه *</label>
            <input id="payroll-payment-amount" type="number" min="0.01"
              max={item.balanceDue} step="0.01" value={amount}
              onChange={event => onAmountChange(event.target.value)} required />
          </div>
          <div className="form-field">
            <label htmlFor="payroll-payment-method">طريقة الدفع *</label>
            <select id="payroll-payment-method" value={method}
              onChange={event => onMethodChange(event.target.value as PaymentMethod)}>
              {PAYMENT_METHODS.map(option => <option key={option.value} value={option.value}>{option.label}</option>)}
            </select>
          </div>
          <div className="form-field">
            <label htmlFor="payroll-payment-reference">رقم مرجعي / إيصال</label>
            <input id="payroll-payment-reference" value={reference}
              onChange={event => onReferenceChange(event.target.value)}
              maxLength={100} placeholder="اختياري" />
          </div>
          <p className="payroll-payment-note">يمكن تسجيل أكثر من دفعة حتى تسوية كامل المستحق. لن يقبل النظام دفعة تتجاوز الرصيد المتبقي.</p>
          <div className="modal-actions">
            <button type="button" className="secondary-button" onClick={onClose} disabled={saving}>إلغاء</button>
            <button type="submit" className="primary-button" disabled={saving}>{saving ? "جارٍ تسجيل الدفعة..." : "تأكيد تسجيل الدفعة"}</button>
          </div>
        </form>
      </section>
    </div>
  );
}
