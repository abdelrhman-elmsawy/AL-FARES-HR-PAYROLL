import { FormEvent, useCallback, useEffect, useMemo, useState } from "react";
import { Check, Clock3, RefreshCw, ShieldCheck, X } from "lucide-react";
import { ApiError, apiRequest } from "./api";
import { DailyAttendanceItem, DailyAttendanceResponse } from "./attendanceTypes";

type OvertimeRecord = {
  id: string;
  attendanceSessionId: string;
  employeeId: string;
  employeeCode: string;
  employeeName: string;
  workDate: string;
  requestedHours: number;
  approvedHours: number | null;
  calculationMode: "standardHourly" | "multiplier" | "fixedAmount" | "unpaid";
  appliedRate: number | null;
  appliedMultiplier: number | null;
  approvedAmount: number | null;
  status: "pending" | "approved" | "rejected" | "cancelled";
  reason: string;
  requestedAtUtc: string;
  reviewedAtUtc: string | null;
};

function cairoDate() {
  const parts = new Intl.DateTimeFormat("en-CA", {
    timeZone: "Africa/Cairo", year: "numeric", month: "2-digit", day: "2-digit"
  }).formatToParts(new Date());
  const values = Object.fromEntries(parts.map(part => [part.type, part.value]));
  return values.year + "-" + values.month + "-" + values.day;
}

function statusLabel(status: OvertimeRecord["status"]) {
  if (status === "pending") return "في انتظار الاعتماد";
  if (status === "approved") return "معتمد";
  if (status === "rejected") return "مرفوض";
  return "ملغي";
}

function money(value: number | null) {
  return value === null ? "—" : value.toLocaleString("ar-EG", {
    minimumFractionDigits: 2, maximumFractionDigits: 2
  }) + " ج.م";
}

export default function OvertimePage({
  token, canCreate, canReview, employeeMode = false
}: {
  token: string;
  canCreate: boolean;
  canReview: boolean;
  employeeMode?: boolean;
}) {
  const [date, setDate] = useState(cairoDate);
  const [sessions, setSessions] = useState<DailyAttendanceItem[]>([]);
  const [records, setRecords] = useState<OvertimeRecord[]>([]);
  const [sessionId, setSessionId] = useState("");
  const [hours, setHours] = useState("1");
  const [reason, setReason] = useState("");
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [reviewingId, setReviewingId] = useState("");
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");

  const completedSessions = useMemo(
    () => sessions.filter(item => item.id && item.checkInUtc && item.checkOutUtc),
    [sessions]
  );
  const blockedSessionIds = useMemo(
    () => new Set(records.filter(item => item.status === "pending" || item.status === "approved")
      .map(item => item.attendanceSessionId)),
    [records]
  );
  const availableSessions = completedSessions.filter(item => item.id && !blockedSessionIds.has(item.id));

  const load = useCallback(async (preserveNotice = false) => {
    setLoading(true);
    setError("");
    if (!preserveNotice) setNotice("");
    try {
      const [attendanceSessions, overtime] = await Promise.all([
        employeeMode
          ? apiRequest<DailyAttendanceItem | undefined>("/api/attendance/me", token)
              .then(session => session ? [session] : [])
          : apiRequest<DailyAttendanceResponse>(
              "/api/attendance/daily?workDate=" + encodeURIComponent(date), token
            ).then(response => response.sessions),
        apiRequest<OvertimeRecord[]>(
          "/api/overtime/records?from=" + encodeURIComponent(date) + "&to=" + encodeURIComponent(date), token
        )
      ]);
      setSessions(attendanceSessions);
      setRecords(overtime);
      setSessionId("");
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تحميل بيانات العمل الإضافي.");
    } finally {
      setLoading(false);
    }
  }, [date, token, employeeMode]);

  useEffect(() => { void load(); }, [load]);

  async function createRequest(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const requestedHours = Number(hours);
    if (!sessionId) return;
    if (!Number.isFinite(requestedHours) || requestedHours <= 0 || requestedHours > 24) {
      setError("ساعات العمل الإضافي يجب أن تكون أكبر من صفر ولا تزيد عن 24.");
      return;
    }
    setSaving(true);
    setError("");
    setNotice("");
    try {
      await apiRequest("/api/overtime/sessions/" + sessionId + "/requests", token, {
        method: "POST",
        body: JSON.stringify({ requestedHours, reason: reason.trim() })
      });
      setReason("");
      await load(true);
      setNotice("تم تسجيل طلب العمل الإضافي وإرساله للمدير.");
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تسجيل طلب العمل الإضافي.");
    } finally {
      setSaving(false);
    }
  }

  async function review(recordId: string, decision: "approved" | "rejected") {
    setReviewingId(recordId);
    setError("");
    setNotice("");
    try {
      await apiRequest("/api/overtime/requests/" + recordId + "/review", token, {
        method: "POST",
        body: JSON.stringify({ decision, approvedHours: null, notes: null })
      });
      await load(true);
      setNotice(decision === "approved"
        ? "تم اعتماد ساعات العمل الإضافي وحساب قيمتها."
        : "تم رفض طلب العمل الإضافي.");
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذرت مراجعة طلب العمل الإضافي.");
    } finally {
      setReviewingId("");
    }
  }

  return (
    <>
      <div className="overtime-intro">
        <div>
          <p className="eyebrow">إدارة الموارد البشرية</p>
          <h2>العمل الإضافي</h2>
          <p className="muted">{employeeMode
            ? "قدّم طلب العمل الإضافي بعد تسجيل الانصراف، وتابع قرار الإدارة."
            : "طلبات الإضافي بعد اكتمال الانصراف، مع تثبيت سياسة الحساب وقت الطلب."}</p>
        </div>
        <div className="overtime-controls">
          <label className="attendance-date"><Clock3 size={16} /><input type="date" value={date} onChange={event => setDate(event.target.value)} disabled={employeeMode} /></label>
          <button type="button" className="secondary-button" onClick={() => void load()} disabled={loading}>
            <RefreshCw size={15} /> تحديث
          </button>
        </div>
      </div>

      <div className="leave-summary">
        <div><span><Clock3 size={17} /></span><strong>{records.length}</strong><small>إجمالي الطلبات</small></div>
        <div><span><ShieldCheck size={17} /></span><strong>{records.filter(item => item.status === "pending").length}</strong><small>في انتظار الاعتماد</small></div>
        <div><span><Check size={17} /></span><strong>{records.filter(item => item.status === "approved").length}</strong><small>طلبات معتمدة</small></div>
      </div>

      {error && <div className="inline-error" role="alert">{error}</div>}
      {notice && <div className="inline-success" role="status">{notice}</div>}

      {canCreate && (
        <section className="panel overtime-create-panel">
          <div className="schedule-panel-heading">
            <div><h3>{employeeMode ? "طلب عمل إضافي جديد" : "تسجيل طلب عمل إضافي"}</h3><p>لا يظهر هنا إلا سجل حضور مكتمل للعامل.</p></div>
          </div>
          <form className="overtime-request-form" onSubmit={createRequest}>
            <div className="form-field">
              <label>سجل الحضور المكتمل *</label>
              <select value={sessionId} onChange={event => setSessionId(event.target.value)}
                required disabled={loading || availableSessions.length === 0}>
                {availableSessions.length === 0 && <option value="">لا توجد سجلات حضور مكتملة متاحة</option>}
                {availableSessions.map(item => <option key={item.id!} value={item.id!}>
                  {item.employeeName} — {item.employeeCode} ({item.workDate})
                </option>)}
              </select>
            </div>
            <div className="form-field">
              <label>عدد ساعات الإضافي *</label>
              <input type="number" min="0.25" max="24" step="0.25" value={hours}
                onChange={event => setHours(event.target.value)} required />
            </div>
            <div className="form-field overtime-reason-field">
              <label>سبب العمل الإضافي *</label>
              <input value={reason} onChange={event => setReason(event.target.value)}
                maxLength={1000} required placeholder="مثال: جرد مخزون بعد نهاية الدوام" />
            </div>
            <div className="overtime-submit-row">
              <span>{employeeMode ? "سيعتمد المدير الساعات ويثبت قيمة المستحق." : "المدير وحده يعتمد الساعات ويثبت قيمة المستحق."}</span>
              <button type="submit" className="primary-button" disabled={saving || !sessionId}>
                {saving ? "جارٍ الإرسال..." : "إرسال للمراجعة"}
              </button>
            </div>
          </form>
          {completedSessions.length === 0 && <p className="schedule-footnote"><Clock3 size={14} /> لا يمكن إنشاء طلب قبل اكتمال الحضور والانصراف.</p>}
        </section>
      )}

      <section className="panel overtime-list-panel">
        <div className="leave-list-heading"><div><h3>{employeeMode ? "طلباتي" : "طلبات العمل الإضافي"}</h3><p>{date} · {records.length} طلب</p></div></div>
        {loading ? <div className="table-message">جارٍ تحميل الطلبات...</div> : records.length === 0 ? (
          <div className="schedule-empty"><Clock3 size={24} /><strong>لا توجد طلبات عمل إضافي في هذا اليوم</strong>
            <p>ستظهر الطلبات هنا بعد تسجيلها.</p></div>
        ) : (
          <div className="table-wrap">
            <table className="leave-table">
              <thead><tr><th>العامل</th><th>ساعات مطلوبة</th><th>ساعات معتمدة</th>
                <th>طريقة الحساب</th><th>المستحق</th><th>الحالة</th>{canReview && <th>الإجراء</th>}</tr></thead>
              <tbody>{records.map(record => (
                <tr key={record.id}>
                  <td><div className="leave-employee"><strong>{record.employeeName}</strong><small>{record.employeeCode}</small></div></td>
                  <td>{record.requestedHours.toLocaleString("ar-EG")} ساعة</td>
                  <td>{record.approvedHours === null ? "—" : record.approvedHours.toLocaleString("ar-EG") + " ساعة"}</td>
                  <td>{record.calculationMode === "standardHourly" ? "سعر ساعة ثابت"
                    : record.calculationMode === "multiplier" ? "مضاعف سعر الساعة"
                    : record.calculationMode === "fixedAmount" ? "مبلغ ثابت" : "بدون مقابل"}</td>
                  <td>{money(record.approvedAmount)}</td>
                  <td><span className={"leave-status " + record.status}>{statusLabel(record.status)}</span></td>
                  {canReview && <td>{record.status === "pending" ? (
                    <div className="leave-review-actions">
                      <button type="button" className="leave-approve" disabled={reviewingId === record.id}
                        onClick={() => void review(record.id, "approved")}><Check size={15} /> اعتماد</button>
                      <button type="button" className="leave-reject" disabled={reviewingId === record.id}
                        onClick={() => void review(record.id, "rejected")}><X size={15} /> رفض</button>
                    </div>
                  ) : <span className="muted-action">تمت المراجعة</span>}</td>}
                </tr>
              ))}</tbody>
            </table>
          </div>
        )}
      </section>
    </>
  );
}
