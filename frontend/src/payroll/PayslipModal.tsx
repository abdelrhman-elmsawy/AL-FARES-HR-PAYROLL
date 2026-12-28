import { FileText, X } from "lucide-react";
import {
  LINE_LABELS,
  PayrollItem,
  PayrollPeriodDetails,
  STATUS_LABELS,
  formatDate,
  formatDateTime,
  methodLabel,
  money
} from "./types";

export function PayslipModal({
  item,
  details,
  onClose
}: {
  item: PayrollItem;
  details: PayrollPeriodDetails;
  onClose: () => void;
}) {
  return (
    <div className="payslip-preview-backdrop" role="presentation">
      <div className="payslip-preview-toolbar">
        <p>معاينة قسيمة الراتب · من نافذة الطباعة اختر «حفظ كملف PDF» للتصدير.</p>
        <div>
          <button type="button" className="primary-button" onClick={() => window.print()}>
            <FileText size={15} /> طباعة / حفظ PDF
          </button>
          <button type="button" className="secondary-button" onClick={onClose}>
            <X size={15} /> إغلاق
          </button>
        </div>
      </div>
      <article className="payslip-print-document" dir="rtl">
        <header className="payslip-print-header">
          <div className="payslip-brand">
            <img src={`${import.meta.env.BASE_URL}brand/logo.svg`} alt="شعار شركة الفارس" />
            <div><strong>الفارس</strong><span>للتجارة واستيراد الأدوات المنزلية</span></div>
          </div>
          <div className="payslip-title">
            <h2>قسيمة راتب</h2>
            <p>بيان تفصيلي بالاستحقاق والصرف</p>
          </div>
        </header>

        <section className="payslip-identity-grid">
          <div><span>اسم العامل</span><strong>{item.employeeName}</strong></div>
          <div><span>كود العامل</span><strong>{item.employeeCode}</strong></div>
          <div><span>فترة الاستحقاق</span><strong>{formatDate(details.startsOn)} – {formatDate(details.endsOn)}</strong></div>
          <div><span>حالة الفترة</span><strong>{STATUS_LABELS[details.status]}</strong></div>
        </section>

        <section className="payslip-section">
          <h3>تفاصيل الأجر والخصومات</h3>
          <div className="payslip-lines-table">
            <div className="payslip-line-heading"><span>البيان</span><span>القيمة</span></div>
            {item.lines.filter(line => line.direction === "addsToEmployeeBalance").map(line => (
              <div className="payslip-line-row" key={line.id}>
                <span><strong>{LINE_LABELS[line.type]}</strong><small>{line.description}</small></span>
                <b>{money(line.amount)}</b>
              </div>
            ))}
            <div className="payslip-line-row payslip-line-total"><strong>إجمالي الأجور والإضافات</strong><b>{money(item.grossEarnings)}</b></div>
            {item.lines.filter(line => line.direction === "reducesEmployeeBalance").map(line => (
              <div className="payslip-line-row" key={line.id}>
                <span><strong>{LINE_LABELS[line.type]}</strong><small>{line.description}</small></span>
                <b className="payslip-deduction">{money(line.amount)}</b>
              </div>
            ))}
            <div className="payslip-line-row payslip-line-total"><strong>إجمالي الخصومات</strong><b>{money(item.totalDeductions)}</b></div>
          </div>
        </section>

        <section className="payslip-balance-grid">
          <div><span>صافي المستحق</span><strong>{money(item.netPayable)}</strong></div>
          <div><span>إجمالي المدفوع</span><strong>{money(item.paidAmount)}</strong></div>
          <div><span>الرصيد المتبقي</span><strong>{money(item.balanceDue)}</strong></div>
        </section>

        <section className="payslip-section">
          <h3>سجل الدفعات</h3>
          {item.payments.length === 0 ? (
            <p className="payslip-empty">لم يتم تسجيل دفعات لهذه القسيمة حتى الآن.</p>
          ) : (
            <div className="payslip-lines-table">
              <div className="payslip-payment-heading">
                <span>تاريخ الصرف</span><span>طريقة الدفع</span><span>المرجع</span><span>المبلغ</span>
              </div>
              {item.payments.map(payment => (
                <div className="payslip-payment-row" key={payment.id}>
                  <span>{formatDateTime(payment.paidAtUtc)}</span>
                  <span>{methodLabel(payment.paymentMethod)}</span>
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
          <small>تم إنشاء هذه القسيمة من نظام إدارة العاملين والمرتبات.</small>
        </footer>
      </article>
    </div>
  );
}
