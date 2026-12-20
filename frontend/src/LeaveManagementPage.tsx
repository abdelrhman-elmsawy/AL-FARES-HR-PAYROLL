import { FormEvent, useCallback, useEffect, useState } from "react";
import { CalendarDays, Check, Plus, RefreshCw, ShieldCheck, X } from "lucide-react";
import { ApiError, apiRequest, Employee } from "./api";

type LeaveType = {
  id: string;
  name: string;
  isPaid: boolean;
  isActive: boolean;
};

type LeaveRequest = {
  id: string;
  employeeId: string;
  employeeCode: string;
  employeeName: string;
  leaveTypeId: string;
  leaveTypeName: string;
  isPaid: boolean;
  startsOn: string;
  endsOn: string;
  status: "pending" | "approved" | "rejected" | "cancelled";
  reason: string;
  reviewNotes: string | null;
  createdAtUtc: string;
};

function todayInCairo() {
  const values = new Intl.DateTimeFormat("en-CA", {
    timeZone: "Africa/Cairo",
    year: "numeric",
    month: "2-digit",
    day: "2-digit"
  }).formatToParts(new Date()).reduce<Record<string, string>>((result, part) => {
    result[part.type] = part.value;
    return result;
  }, {});
  return values.year + "-" + values.month + "-" + values.day;
}

function statusLabel(status: LeaveRequest["status"]) {
  if (status === "pending") return "في انتظار المراجعة";
  if (status === "approved") return "معتمد";
  if (status === "rejected") return "مرفوض";
  return "ملغي";
}

export default function LeaveManagementPage({
  token,
  canCreate,
  canReview,
  ownEmployeeId
}: {
  token: string;
  canCreate: boolean;
  canReview: boolean;
  ownEmployeeId?: string | null;
}) {
  const [employees, setEmployees] = useState<Employee[]>([]);
  const [types, setTypes] = useState<LeaveType[]>([]);
  const [requests, setRequests] = useState<LeaveRequest[]>([]);
  const [employeeId, setEmployeeId] = useState("");
  const [leaveTypeId, setLeaveTypeId] = useState("");
  const [startsOn, setStartsOn] = useState(todayInCairo);
  const [endsOn, setEndsOn] = useState(todayInCairo);
  const [reason, setReason] = useState("");
  const [showTypeForm, setShowTypeForm] = useState(false);
  const [typeName, setTypeName] = useState("");
  const [typeIsPaid, setTypeIsPaid] = useState(true);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [reviewingId, setReviewingId] = useState("");
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");

  const load = useCallback(async () => {
    setLoading(true);
    setError("");
    try {
      const [employeeData, typeData, requestData] = await Promise.all([
        ownEmployeeId
          ? Promise.resolve([] as Employee[])
          : apiRequest<Employee[]>("/api/employees", token),
        apiRequest<LeaveType[]>("/api/leaves/types", token),
        apiRequest<LeaveRequest[]>("/api/leaves/requests", token)
      ]);
      const activeEmployees = employeeData.filter(employee => employee.status === "active");
      setEmployees(activeEmployees);
      setTypes(typeData.filter(item => item.isActive));
      setRequests(requestData);
      setEmployeeId(ownEmployeeId ?? (current => activeEmployees.some(item => item.id === current) ? current : (activeEmployees[0]?.id ?? "")));
      setLeaveTypeId(current => typeData.some(item => item.id === current && item.isActive) ? current : (typeData.find(item => item.isActive)?.id ?? ""));
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تحميل بيانات الإجازات.");
    } finally {
      setLoading(false);
    }
  }, [token, ownEmployeeId]);

  useEffect(() => { void load(); }, [load]);

  async function createLeaveType(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setSaving(true);
    setError("");
    setNotice("");
    try {
      await apiRequest("/api/leaves/types", token, {
        method: "POST",
        body: JSON.stringify({ name: typeName.trim(), isPaid: typeIsPaid })
      });
      setTypeName("");
      setShowTypeForm(false);
      await load();
      setNotice("تمت إضافة نوع الإجازة.");
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر إضافة نوع الإجازة.");
    } finally {
      setSaving(false);
    }
  }

  async function createRequest(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setSaving(true);
    setError("");
    setNotice("");
    try {
      await apiRequest("/api/leaves/requests", token, {
        method: "POST",
        body: JSON.stringify({ employeeId, leaveTypeId, startsOn, endsOn, reason: reason.trim() })
      });
      setReason("");
      await load();
      setNotice("تم تسجيل طلب الإجازة وإرساله للمراجعة.");
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تسجيل طلب الإجازة.");
    } finally {
      setSaving(false);
    }
  }

  async function reviewRequest(requestId: string, decision: "approved" | "rejected") {
    setReviewingId(requestId);
    setError("");
    setNotice("");
    try {
      await apiRequest("/api/leaves/requests/" + requestId + "/review", token, {
        method: "POST",
        body: JSON.stringify({ decision, notes: null })
      });
      await load();
      setNotice(decision === "approved" ? "تم اعتماد طلب الإجازة." : "تم رفض طلب الإجازة.");
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذرت مراجعة طلب الإجازة.");
    } finally {
      setReviewingId("");
    }
  }

  return (
    <>
      <div className="leave-intro">
        <div>
          <p className="eyebrow">الموارد البشرية</p>
          <h2>إدارة الإجازات</h2>
          <p className="muted">{ownEmployeeId
            ? "قدّم طلب إجازتك وتابع حالته بعد مراجعة الإدارة."
            : "تسجيل الإجازات ومراجعة الطلبات مع تمييز الإجازات المدفوعة وغير المدفوعة."}</p>
        </div>
        <button type="button" className="secondary-button" onClick={() => void load()} disabled={loading}>
          <RefreshCw size={15} /> تحديث البيانات
        </button>
      </div>

      <div className="leave-summary">
        <div><span><CalendarDays size={17} /></span><strong>{requests.length}</strong><small>إجمالي الطلبات</small></div>
        <div><span><ShieldCheck size={17} /></span><strong>{requests.filter(item => item.status === "pending").length}</strong><small>طلبات معلّقة</small></div>
        <div><span><Check size={17} /></span><strong>{requests.filter(item => item.status === "approved").length}</strong><small>طلبات معتمدة</small></div>
      </div>

      {error && <div className="inline-error" role="alert">{error}</div>}
      {notice && <div className="inline-success" role="status">{notice}</div>}

      {canCreate && (
        <section className="panel leave-form-panel">
          <div className="schedule-panel-heading">
            <div><h3>تسجيل طلب إجازة</h3><p>سيظل الطلب معلّقًا حتى يراجعه مدير النظام.</p></div>
            {canReview && <button type="button" className="secondary-button" onClick={() => setShowTypeForm(value => !value)}>
              <Plus size={15} /> نوع إجازة جديد
            </button>}
          </div>

          {showTypeForm && canReview && (
            <form className="leave-type-form" onSubmit={createLeaveType}>
              <div className="form-field"><label>اسم نوع الإجازة *</label><input value={typeName} onChange={event => setTypeName(event.target.value)} maxLength={100} required placeholder="مثال: إجازة سنوية" /></div>
              <label className="leave-paid-toggle"><input type="checkbox" checked={typeIsPaid} onChange={event => setTypeIsPaid(event.target.checked)} /> إجازة مدفوعة</label>
              <div className="leave-type-actions">
                <button type="button" className="secondary-button" onClick={() => setShowTypeForm(false)} disabled={saving}>إلغاء</button>
                <button type="submit" className="primary-button" disabled={saving}>{saving ? "جارٍ الحفظ..." : "حفظ النوع"}</button>
              </div>
            </form>
          )}

          <form className="leave-request-form" onSubmit={createRequest}>
            {!ownEmployeeId && <div className="form-field"><label>العامل *</label><select value={employeeId} onChange={event => setEmployeeId(event.target.value)} required disabled={employees.length === 0}>
              {employees.length === 0 && <option value="">لا يوجد عامل نشط</option>}
              {employees.map(employee => <option key={employee.id} value={employee.id}>{employee.fullName} — {employee.employeeCode}</option>)}
            </select></div>}
            <div className="form-field"><label>نوع الإجازة *</label><select value={leaveTypeId} onChange={event => setLeaveTypeId(event.target.value)} required disabled={types.length === 0}>
              {types.length === 0 && <option value="">أضف نوع إجازة أولًا</option>}
              {types.map(type => <option key={type.id} value={type.id}>{type.name} — {type.isPaid ? "مدفوعة" : "غير مدفوعة"}</option>)}
            </select></div>
            <div className="form-field"><label>من تاريخ *</label><input type="date" value={startsOn} onChange={event => setStartsOn(event.target.value)} required /></div>
            <div className="form-field"><label>إلى تاريخ *</label><input type="date" min={startsOn} value={endsOn} onChange={event => setEndsOn(event.target.value)} required /></div>
            <div className="form-field leave-reason-field"><label>سبب الإجازة *</label><input value={reason} onChange={event => setReason(event.target.value)} maxLength={1000} required placeholder="اكتب سبب الطلب..." /></div>
            <div className="leave-submit-row"><span>لا يتم اعتماد الإجازة تلقائيًا عند تسجيل الطلب.</span><button type="submit" className="primary-button" disabled={saving || !employeeId || !leaveTypeId}>{saving ? "جارٍ الإرسال..." : "إرسال للمراجعة"}</button></div>
          </form>
        </section>
      )}

      <section className="panel leave-list-panel">
        <div className="leave-list-heading"><div><h3>طلبات الإجازات</h3><p>الطلبات المسجلة داخل الشركة مرتبة من الأحدث.</p></div></div>
        {loading ? (
          <div className="table-message">جارٍ تحميل طلبات الإجازات...</div>
        ) : requests.length === 0 ? (
          <div className="schedule-empty"><CalendarDays size={24} /><strong>لا توجد طلبات إجازة حتى الآن</strong><p>ستظهر الطلبات الجديدة هنا بعد تسجيلها.</p></div>
        ) : (
          <div className="table-wrap">
            <table className="leave-table">
              <thead><tr><th>العامل</th><th>نوع الإجازة</th><th>المدة</th><th>السبب</th><th>الحالة</th>{canReview && <th>الإجراء</th>}</tr></thead>
              <tbody>
                {requests.map(request => (
                  <tr key={request.id}>
                    <td><div className="leave-employee"><strong>{request.employeeName}</strong><small>{request.employeeCode}</small></div></td>
                    <td><span>{request.leaveTypeName}</span><small className={request.isPaid ? "leave-paid" : "leave-unpaid"}>{request.isPaid ? "مدفوعة" : "غير مدفوعة"}</small></td>
                    <td><span className="leave-dates">{request.startsOn} — {request.endsOn}</span></td>
                    <td className="leave-reason-cell">{request.reason}</td>
                    <td><span className={"leave-status " + request.status}>{statusLabel(request.status)}</span>{request.reviewNotes && <small className="leave-review-notes">{request.reviewNotes}</small>}</td>
                    {canReview && <td>{request.status === "pending" ? (
                      <div className="leave-review-actions">
                        <button type="button" className="leave-approve" disabled={reviewingId === request.id} onClick={() => void reviewRequest(request.id, "approved")} aria-label="اعتماد الطلب"><Check size={15} /> اعتماد</button>
                        <button type="button" className="leave-reject" disabled={reviewingId === request.id} onClick={() => void reviewRequest(request.id, "rejected")} aria-label="رفض الطلب"><X size={15} /> رفض</button>
                      </div>
                    ) : <span className="muted-action">تمت المراجعة</span>}</td>}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </>
  );
}
