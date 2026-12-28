import { FormEvent } from "react";
import { CreditCard, X } from "lucide-react";
import { PAYMENT_METHODS, PaymentMethod, money } from "./types";

export function BulkPaymentModal({
  payableCount,
  totalDue,
  method,
  reference,
  saving,
  onMethodChange,
  onReferenceChange,
  onClose,
  onSubmit
}: {
  payableCount: number;
  totalDue: number;
  method: PaymentMethod;
  reference: string;
  saving: boolean;
  onMethodChange: (value: PaymentMethod) => void;
  onReferenceChange: (value: string) => void;
  onClose: () => void;
  onSubmit: (event: FormEvent<HTMLFormElement>) => void;
}) {
  return (
    <div
      className="modal-backdrop"
      role="presentation"
      onMouseDown={(event) => {
        if (event.target === event.currentTarget && !saving) onClose();
      }}
    >
      <section
        className="employee-modal payroll-payment-modal"
        role="dialog"
        aria-modal="true"
        aria-labelledby="bulk-payment-title"
      >
        <div className="modal-heading">
          <div>
            <p className="eyebrow">صرف جماعي</p>
            <h2 id="bulk-payment-title">صرف المتبقي لجميع عاملي الفترة</h2>
          </div>
          <button
            type="button"
            className="icon-button"
            onClick={onClose}
            aria-label="إغلاق"
            disabled={saving}
          >
            <X size={18} />
          </button>
        </div>

        <form className="employee-form" onSubmit={onSubmit}>
          <div className="payroll-payment-employee">
            <strong>{payableCount.toLocaleString("ar-EG")} عامل لديهم رصيد مستحق</strong>
            <small>إجمالي المبلغ الذي سيتم صرفه الآن: {money(totalDue)}</small>
          </div>

          <div className="form-field">
            <label htmlFor="bulk-payment-method">طريقة الصرف *</label>
            <select
              id="bulk-payment-method"
              value={method}
              onChange={(event) => onMethodChange(event.target.value as PaymentMethod)}
            >
              {PAYMENT_METHODS.map((option) => (
                <option key={option.value} value={option.value}>
                  {option.label}
                </option>
              ))}
            </select>
          </div>

          <div className="form-field">
            <label htmlFor="bulk-payment-reference">رقم مرجعي / كشف صرف</label>
            <input
              id="bulk-payment-reference"
              value={reference}
              onChange={(event) => onReferenceChange(event.target.value)}
              maxLength={100}
              placeholder="مثال: صرف أسبوع 12 - خزينة"
            />
          </div>

          <p className="payroll-payment-note">
            سيتم تسجيل دفعة مستقلة وموثّقة لكل عامل بالرصيد المتبقي له في معاملة واحدة آمنة ضد التكرار.
          </p>

          <div className="modal-actions">
            <button type="button" className="secondary-button" onClick={onClose} disabled={saving}>
              إلغاء
            </button>
            <button type="submit" className="primary-button" disabled={saving}>
              <CreditCard size={15} /> {saving ? "جارٍ الصرف الجماعي..." : "تأكيد الصرف الجماعي"}
            </button>
          </div>
        </form>
      </section>
    </div>
  );
}
