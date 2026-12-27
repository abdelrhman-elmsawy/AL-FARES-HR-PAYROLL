import { ChevronDown } from "lucide-react";
import { LINE_LABELS, PayrollItem, formatDateTime, methodLabel, money } from "./types";

export function PayrollBreakdown({ items }: { items: PayrollItem[] }) {
  return (
    <section className="panel payroll-detail-breakdown">
      <div className="finance-ledger-toolbar">
        <div>
          <h3>تفاصيل البنود وسجل الصرف</h3>
          <p>افتح العامل لعرض طريقة حساب المستحقات والدفعات المسجلة.</p>
        </div>
      </div>
      <div className="payroll-breakdown-list">
        {items.map(item => (
          <details className="payroll-breakdown-item" key={item.id}>
            <summary>
              <span><strong>{item.employeeName}</strong><small>{item.employeeCode}</small></span>
              <span>{money(item.netPayable)} <ChevronDown size={15} /></span>
            </summary>
            <div className="payroll-breakdown-content">
              <div>
                <h4>بنود الحساب</h4>
                {item.lines.length === 0 ? <p className="muted">لا توجد بنود تفصيلية.</p> : (
                  <ul className="payroll-line-list">
                    {item.lines.map(line => (
                      <li key={line.id}>
                        <span><strong>{LINE_LABELS[line.type]}</strong><small>{line.description}</small></span>
                        <b className={line.direction === "addsToEmployeeBalance" ? "payroll-line-add" : "payroll-line-subtract"}>
                          {line.direction === "reducesEmployeeBalance" ? "− " : "+ "}{money(line.amount)}
                        </b>
                      </li>
                    ))}
                  </ul>
                )}
              </div>
              <div>
                <h4>سجل الدفعات</h4>
                {item.payments.length === 0 ? <p className="muted">لم يتم تسجيل دفعات لهذا العامل بعد.</p> : (
                  <ul className="payroll-line-list payroll-payment-list">
                    {item.payments.map(payment => (
                      <li key={payment.id}>
                        <span>
                          <strong>{methodLabel(payment.paymentMethod)}</strong>
                          <small>{formatDateTime(payment.paidAtUtc)}{payment.referenceNumber ? " · مرجع " + payment.referenceNumber : ""}</small>
                        </span>
                        <b>{money(payment.amount)}</b>
                      </li>
                    ))}
                  </ul>
                )}
              </div>
            </div>
          </details>
        ))}
      </div>
    </section>
  );
}
