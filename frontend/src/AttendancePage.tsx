import { useCallback, useEffect, useState } from "react";
import { CalendarDays, CheckCircle2, Clock3, LogIn, LogOut, RefreshCw, Search, ShieldCheck, Users } from "lucide-react";
import { apiRequest, ApiError } from "./api";
import { DailyAttendanceItem, DailyAttendanceResponse } from "./attendanceTypes";

type AttendancePageProps = {
  token: string;
  canRecord: boolean;
};

function getCairoDate() {
  const parts = new Intl.DateTimeFormat("en-CA", {
    timeZone: "Africa/Cairo",
    year: "numeric",
    month: "2-digit",
    day: "2-digit"
  }).formatToParts(new Date());
  const values = Object.fromEntries(parts.map(part => [part.type, part.value]));
  return `${values.year}-${values.month}-${values.day}`;
}

function formatTime(value: string | null) {
  if (!value) return "—";
  return new Intl.DateTimeFormat("ar-EG", {
    timeZone: "Africa/Cairo",
    hour: "2-digit",
    minute: "2-digit"
  }).format(new Date(value));
}

function statusText(status: DailyAttendanceItem["status"]) {
  if (status === null) return "لم يسجل الحضور";
  const labels: Record<Exclude<DailyAttendanceItem["status"], null>, string> = {
    present: "حاضر",
    late: "متأخر",
    absent: "غائب",
    leave: "إجازة",
    holiday: "عطلة",
    restDay: "راحة أسبوعية",
    incomplete: "سجل غير مكتمل"
  };
  return labels[status];
}

export default function AttendancePage({ token, canRecord }: AttendancePageProps) {
  const [date, setDate] = useState(getCairoDate);
  const [sessions, setSessions] = useState<DailyAttendanceItem[]>([]);
  const [loading, setLoading] = useState(true);
  const [actionEmployee, setActionEmployee] = useState<string | null>(null);
  const [search, setSearch] = useState("");
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");

  const load = useCallback(async () => {
    setLoading(true);
    setError("");
    try {
      const response = await apiRequest<DailyAttendanceResponse>(
        `/api/attendance/daily?workDate=${encodeURIComponent(date)}`,
        token
      );
      setSessions(response.sessions);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تحميل سجل الحضور.");
    } finally {
      setLoading(false);
    }
  }, [date, token]);

  useEffect(() => { void load(); }, [load]);

  async function record(employeeId: string, action: "check-in" | "check-out") {
    setActionEmployee(employeeId);
    setError("");
    setNotice("");
    try {
      await apiRequest<unknown>(
        `/api/attendance/employees/${employeeId}/${action}`,
        token,
        { method: "POST" }
      );
      setNotice(action === "check-in" ? "تم تسجيل الحضور بنجاح." : "تم تسجيل الانصراف بنجاح.");
      await load();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تسجيل حركة الحضور.");
    } finally {
      setActionEmployee(null);
    }
  }

  const filtered = sessions.filter(item =>
    [item.employeeName, item.employeeCode].some(value =>
      value.toLocaleLowerCase("ar").includes(search.trim().toLocaleLowerCase("ar"))
    )
  );
  const presentCount = sessions.filter(item => item.checkInUtc !== null).length;
  const lateCount = sessions.filter(item => item.status === "late").length;
  const openCount = sessions.filter(item => item.checkInUtc !== null && item.checkOutUtc === null).length;
  const isToday = date === getCairoDate();

  return (
    <>
      <div className="attendance-intro">
        <div>
          <p className="eyebrow">إدارة الموارد البشرية</p>
          <h2>الحضور والانصراف</h2>
          <p className="muted">متابعة حركات العاملين وتسجيل الحضور والانصراف من لوحة المسؤول.</p>
        </div>
        <div className="attendance-controls">
          <label className="attendance-date"><CalendarDays size={16} /><input type="date" value={date} onChange={event => setDate(event.target.value)} /></label>
          <button className="secondary-button" type="button" onClick={() => void load()} disabled={loading}><RefreshCw size={16} /> تحديث</button>
        </div>
      </div>

      <div className="attendance-stats">
        <div className="attendance-stat"><span><Users size={17} /></span><div><strong>{loading ? "—" : sessions.length}</strong><small>سجلات اليوم</small></div></div>
        <div className="attendance-stat"><span><CheckCircle2 size={17} /></span><div><strong>{loading ? "—" : presentCount}</strong><small>حاضرون</small></div></div>
        <div className="attendance-stat"><span><Clock3 size={17} /></span><div><strong>{loading ? "—" : lateCount}</strong><small>متأخرون</small></div></div>
        <div className="attendance-stat"><span><LogIn size={17} /></span><div><strong>{loading ? "—" : openCount}</strong><small>لم يسجلوا الانصراف</small></div></div>
      </div>

      <section className="panel attendance-list-panel">
        <div className="attendance-toolbar">
          <div><h3>سجل الحضور اليومي</h3><p>{date} · {sessions.length} سجل</p></div>
          <label className="employees-search"><Search size={16} /><input value={search} onChange={event => setSearch(event.target.value)} placeholder="ابحث باسم العامل أو الكود..." /></label>
        </div>
        {error && <div className="inline-error" role="alert">{error}</div>}
        {notice && <div className="inline-success" role="status">{notice}</div>}
        {loading ? (
          <div className="table-message">جارٍ تحميل سجلات الحضور...</div>
        ) : filtered.length === 0 ? (
          <div className="employees-empty">
            <div className="employees-empty-icon"><Clock3 size={26} /></div>
            <strong>{sessions.length === 0 ? "لا يوجد عاملون مسجلون في هذا اليوم" : "لا توجد نتائج مطابقة"}</strong>
            <p>{sessions.length === 0 ? "أضف العاملين للنظام أولاً، ثم ستتم متابعة حضورهم هنا." : "جرّب البحث باسم أو كود مختلف."}</p>
          </div>
        ) : (
          <div className="table-wrap">
            <table className="employees-table attendance-table">
              <thead><tr><th>العامل</th><th>الحضور</th><th>الانصراف</th><th>بداية الدوام</th><th>الحالة</th><th>فترات الخروج</th>{canRecord && <th>الإجراء</th>}</tr></thead>
              <tbody>
                {filtered.map(item => (
                  <tr key={item.employeeId}>
                    <td><div className="employee-name"><span><Users size={15} /></span><div><strong>{item.employeeName}</strong><small>{item.employeeCode}</small></div></div></td>
                    <td><strong className="time-cell">{formatTime(item.checkInUtc)}</strong></td>
                    <td><strong className="time-cell">{formatTime(item.checkOutUtc)}</strong></td>
                    <td>{item.scheduledStartLocal?.slice(0, 5) ?? "—"}</td>
                    <td><span className={`attendance-status ${item.status ?? "notRecorded"}`}>{statusText(item.status)}</span></td>
                    <td><span className="break-count">{item.completedBreakCount} مكتمل</span>{item.openBreakCount > 0 && <span className="break-open"> · خروج مفتوح</span>}</td>
                    {canRecord && <td>
                      {!isToday ? <span className="muted-action">سجل تاريخي</span> :
                        item.checkOutUtc ? <span className="muted-action">تم الانصراف</span> :
                          <button className="attendance-action" type="button" disabled={actionEmployee === item.employeeId} onClick={() => void record(item.employeeId, item.checkInUtc ? "check-out" : "check-in")}>
                            {item.checkInUtc ? <LogOut size={14} /> : <LogIn size={14} />}
                            {actionEmployee === item.employeeId ? "جارٍ..." : item.checkInUtc ? "تسجيل انصراف" : "تسجيل حضور"}
                          </button>}
                    </td>}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
        <div className="attendance-footnote"><ShieldCheck size={15} /> يتم حفظ مصدر التسجيل ووقت الحركة وهوية المسؤول في سجل المراجعة.</div>
      </section>
    </>
  );
}
