import { useCallback, useEffect, useState } from "react";
import { CalendarDays, CheckCircle2, Clock3, Edit3, LogIn, LogOut, PlusCircle, RefreshCw, Search, ShieldCheck, Users } from "lucide-react";
import { apiRequest, ApiError } from "./api";
import { AttendanceCorrectionModal } from "./attendance/AttendanceCorrectionModal";
import { DailyAttendanceItem, DailyAttendanceResponse } from "./attendanceTypes";
import { formatCairoTime, getCairoDate } from "./dateUtils";

type AttendancePageProps = {
  token: string;
  canRecord: boolean;
};

const formatTime = formatCairoTime;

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
  const [editingItem, setEditingItem] = useState<DailyAttendanceItem | null>(null);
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
  const today = getCairoDate();
  const isToday = date === today;
  const isFuture = date > today;

  return (
    <>
      <div className="attendance-intro">
        <div>
          <p className="eyebrow">إدارة الموارد البشرية</p>
          <h2>الحضور والانصراف</h2>
          <p className="muted">متابعة حركات العاملين، التسجيل المباشر، وتعديل أو إضافة أوقات الحضور والانصراف لليوم أو الأيام السابقة.</p>
        </div>
        <div className="attendance-controls">
          <label className="attendance-date">
            <CalendarDays size={16} />
            <input type="date" value={date} onChange={event => setDate(event.target.value)} />
          </label>
          <button className="secondary-button" type="button" onClick={() => void load()} disabled={loading}>
            <RefreshCw size={16} /> تحديث
          </button>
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
          <label className="employees-search">
            <Search size={16} />
            <input value={search} onChange={event => setSearch(event.target.value)} placeholder="ابحث باسم العامل أو الكود..." />
          </label>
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
              <thead>
                <tr>
                  <th>العامل</th>
                  <th>الحضور</th>
                  <th>الانصراف</th>
                  <th>بداية الدوام</th>
                  <th>الحالة</th>
                  <th>فترات الخروج</th>
                  {canRecord && <th>الإجراء</th>}
                </tr>
              </thead>
              <tbody>
                {filtered.map(item => (
                  <tr key={item.employeeId}>
                    <td>
                      <div className="employee-name">
                        <span><Users size={15} /></span>
                        <div>
                          <strong>{item.employeeName}</strong>
                          <small>{item.employeeCode}{item.notes ? ` · ${item.notes}` : ""}</small>
                        </div>
                      </div>
                    </td>
                    <td><strong className="time-cell">{formatTime(item.checkInUtc)}</strong></td>
                    <td><strong className="time-cell">{formatTime(item.checkOutUtc)}</strong></td>
                    <td>{item.scheduledStartLocal?.slice(0, 5) ?? "—"}</td>
                    <td><span className={`attendance-status ${item.status ?? "notRecorded"}`}>{statusText(item.status)}</span></td>
                    <td>
                      <span className="break-count">{item.completedBreakCount} مكتمل</span>
                      {item.openBreakCount > 0 && <span className="break-open"> · خروج مفتوح</span>}
                    </td>
                    {canRecord && (
                      <td>
                        <div className="attendance-row-actions">
                          {isToday && !item.checkOutUtc && (
                            <button
                              className="attendance-action"
                              type="button"
                              disabled={actionEmployee === item.employeeId}
                              onClick={() => void record(item.employeeId, item.checkInUtc ? "check-out" : "check-in")}
                            >
                              {item.checkInUtc ? <LogOut size={14} /> : <LogIn size={14} />}
                              {actionEmployee === item.employeeId ? "جارٍ..." : item.checkInUtc ? "انصراف الآن" : "حضور الآن"}
                            </button>
                          )}
                          {!isFuture && (
                            <button
                              className="attendance-edit-button"
                              type="button"
                              onClick={() => {
                                setError("");
                                setNotice("");
                                setEditingItem(item);
                              }}
                            >
                              {item.id ? <Edit3 size={14} /> : <PlusCircle size={14} />}
                              {item.id ? "تعديل الوقت" : "تسجيل يدوي"}
                            </button>
                          )}
                          {isFuture && <span className="muted-action">يوم مستقبلي</span>}
                        </div>
                      </td>
                    )}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
        <div className="attendance-footnote">
          <ShieldCheck size={15} /> يتم حفظ كل تعديل أو تسجيل يدوي مع السبب والقيم الأصلية وهوية المسؤول في سجل المراجعة.
        </div>
      </section>

      {editingItem && (
        <AttendanceCorrectionModal
          token={token}
          item={editingItem}
          workDate={date}
          onClose={() => setEditingItem(null)}
          onSaved={async (message) => {
            setEditingItem(null);
            setNotice(message);
            await load();
          }}
        />
      )}
    </>
  );
}
