import { Fragment, useCallback, useEffect, useState } from "react";
import { ChevronLeft, ChevronRight, RefreshCw, Search, ShieldCheck } from "lucide-react";
import { ApiError, apiRequest } from "./api";
import { formatCairoDateTime } from "./dateUtils";

type AuditLogItem = {
  id: string;
  actorUserId: string | null;
  actorUsername: string;
  entityName: string;
  entityId: string | null;
  action: string;
  reason: string | null;
  beforeJson: string | null;
  afterJson: string | null;
  occurredAtUtc: string;
};

type AuditLogPageResponse = {
  items: AuditLogItem[];
  totalCount: number;
  page: number;
  pageSize: number;
};

const ENTITY_OPTIONS = [
  { value: "", label: "كل السجلات" },
  { value: "AttendanceSession", label: "الحضور والانصراف" },
  { value: "BreakRecord", label: "الغداء والاستئذان" },
  { value: "PayrollPeriod", label: "فترات الرواتب" },
  { value: "EmployeePayment", label: "دفعات الرواتب" },
  { value: "FinancialTransaction", label: "الحركات المالية" },
  { value: "AdvancePlan", label: "تقسيط السُلف" },
  { value: "Employee", label: "العاملون" },
  { value: "EmployeeSalaryRule", label: "سياسات الأجر" },
  { value: "LeaveRequest", label: "الإجازات" },
  { value: "OvertimeRecord", label: "العمل الإضافي" },
  { value: "AppUser", label: "حسابات الدخول" }
];

export default function AuditLogsPage({ token }: { token: string }) {
  const [entityName, setEntityName] = useState("");
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [data, setData] = useState<AuditLogPageResponse>({ items: [], totalCount: 0, page: 1, pageSize: 50 });
  const [expandedId, setExpandedId] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");

  const load = useCallback(async () => {
    setLoading(true);
    setError("");
    const params = new URLSearchParams({ page: String(page), pageSize: "50" });
    if (entityName) params.set("entityName", entityName);
    if (from) params.set("from", from);
    if (to) params.set("to", to);
    if (search.trim()) params.set("search", search.trim());
    try {
      const response = await apiRequest<AuditLogPageResponse>(`/api/audit-logs?${params.toString()}`, token);
      setData(response);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تحميل سجل المراجعة.");
    } finally {
      setLoading(false);
    }
  }, [entityName, from, to, search, page, token]);

  useEffect(() => { void load(); }, [load]);

  const totalPages = Math.max(1, Math.ceil(data.totalCount / data.pageSize));

  return (
    <>
      <div className="finance-ledger-intro">
        <div>
          <p className="eyebrow">الرقابة والأمان</p>
          <h2>سجل المراجعة والتعديلات</h2>
          <p className="muted">تتبع كامل لكل تعديلات أوقات الحضور، الحركات المالية، الرواتب، وسياسات الأجر بقيم قبل وبعد التعديل.</p>
        </div>
        <button type="button" className="secondary-button" onClick={() => void load()} disabled={loading}>
          <RefreshCw size={15} /> تحديث
        </button>
      </div>

      <section className="panel finance-create-panel">
        <div className="finance-filters audit-filters">
          <select aria-label="نوع السجل" value={entityName} onChange={e => { setEntityName(e.target.value); setPage(1); }}>
            {ENTITY_OPTIONS.map(opt => <option key={opt.value} value={opt.value}>{opt.label}</option>)}
          </select>
          <label>من <input type="date" value={from} onChange={e => { setFrom(e.target.value); setPage(1); }} /></label>
          <label>إلى <input type="date" value={to} min={from || undefined} onChange={e => { setTo(e.target.value); setPage(1); }} /></label>
          <label className="employees-search">
            <Search size={15} />
            <input value={search} onChange={e => { setSearch(e.target.value); setPage(1); }} placeholder="بحث بالمستخدم أو السبب أو الإجراء..." />
          </label>
        </div>
      </section>

      {error && <div className="inline-error" role="alert">{error}</div>}

      <section className="panel finance-ledger-panel">
        <div className="finance-ledger-toolbar">
          <div>
            <h3>سجل العمليات</h3>
            <p>{data.totalCount.toLocaleString("ar-EG")} سجل · صفحة {page} من {totalPages}</p>
          </div>
          <div className="audit-pagination">
            <button type="button" className="secondary-button" disabled={page <= 1 || loading} onClick={() => setPage(p => Math.max(1, p - 1))}>
              <ChevronRight size={15} /> السابق
            </button>
            <button type="button" className="secondary-button" disabled={page >= totalPages || loading} onClick={() => setPage(p => Math.min(totalPages, p + 1))}>
              التالي <ChevronLeft size={15} />
            </button>
          </div>
        </div>

        {loading ? (
          <div className="table-message">جارٍ تحميل سجل المراجعة...</div>
        ) : data.items.length === 0 ? (
          <div className="schedule-empty">
            <ShieldCheck size={24} />
            <strong>لا توجد سجلات مراجعة مطابقة</strong>
            <p>جرّب تعديل خيارات التصفية أو الفترة الزمنية.</p>
          </div>
        ) : (
          <div className="table-wrap">
            <table className="leave-table">
              <thead>
                <tr>
                  <th>التاريخ والوقت</th>
                  <th>المسؤول</th>
                  <th>السجل</th>
                  <th>الإجراء</th>
                  <th>السبب</th>
                  <th>التفاصيل</th>
                </tr>
              </thead>
              <tbody>
                {data.items.map(item => {
                  const isOpen = expandedId === item.id;
                  const hasDiff = Boolean(item.beforeJson || item.afterJson);
                  return (
                    <Fragment key={item.id}>
                      <tr>
                        <td className="time-cell">{formatCairoDateTime(item.occurredAtUtc)}</td>
                        <td><strong>{item.actorUsername || "النظام"}</strong></td>
                        <td><span className="cycle-badge">{item.entityName}</span></td>
                        <td><strong>{item.action}</strong></td>
                        <td className="finance-description-cell">{item.reason || "—"}</td>
                        <td>
                          {hasDiff ? (
                            <button type="button" className="payroll-select-button" onClick={() => setExpandedId(isOpen ? null : item.id)}>
                              {isOpen ? "إخفاء" : "قبل / بعد"}
                            </button>
                          ) : <span className="muted-action">—</span>}
                        </td>
                      </tr>
                      {isOpen && (
                        <tr key={`${item.id}-details`} className="audit-diff-row">
                          <td colSpan={6}>
                            <div className="audit-diff-grid">
                              {item.beforeJson && (
                                <div>
                                  <strong>قبل التعديل</strong>
                                  <pre dir="ltr">{item.beforeJson}</pre>
                                </div>
                              )}
                              {item.afterJson && (
                                <div>
                                  <strong>بعد التعديل</strong>
                                  <pre dir="ltr">{item.afterJson}</pre>
                                </div>
                              )}
                            </div>
                          </td>
                        </tr>
                      )}
                    </Fragment>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </>
  );
}
