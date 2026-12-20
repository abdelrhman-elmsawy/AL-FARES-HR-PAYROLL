import { useCallback, useEffect, useMemo, useState } from "react";
import type { FormEvent } from "react";
import { CalendarDays, CheckCircle2, Coffee, LogIn, LogOut, RefreshCw, Timer } from "lucide-react";
import { ApiError, apiRequest } from "./api";
import { DailyAttendanceItem, DailyAttendanceResponse } from "./attendanceTypes";

type BreakType = "lunch" | "personalPermission" | "officialMission" | "other";
type BreakStatus = "open" | "completed" | "cancelled" | "corrected";
type AttendanceBreak = {
  id: string; attendanceSessionId: string; employeeId: string; employeeCode: string;
  employeeName: string; workDate: string; type: BreakType; status: BreakStatus;
  startedAtUtc: string; endedAtUtc: string | null; isPaid: boolean; reason: string | null;
};
const typeLabels: Record<BreakType, string> = {
  lunch: "غداء", personalPermission: "استئذان شخصي", officialMission: "مأمورية رسمية", other: "خروج آخر"
};
const statusLabels: Record<BreakStatus, string> = {
  open: "خارج الآن", completed: "مكتمل", cancelled: "ملغي", corrected: "مصحح"
};
function cairoDate() {
  const parts = new Intl.DateTimeFormat("en-CA", { timeZone: "Africa/Cairo", year: "numeric", month: "2-digit", day: "2-digit" }).formatToParts(new Date());
  const values = Object.fromEntries(parts.map(part => [part.type, part.value]));
  return values.year + "-" + values.month + "-" + values.day;
}
function displayTime(value: string | null) {
  return value ? new Intl.DateTimeFormat("ar-EG", { timeZone: "Africa/Cairo", hour: "2-digit", minute: "2-digit" }).format(new Date(value)) : "—";
}

export default function BreaksPage({ token, employeeMode, canViewAll }: {
  token: string; employeeMode: boolean; canViewAll: boolean;
}) {
  const [date, setDate] = useState(cairoDate);
  const [sessions, setSessions] = useState<DailyAttendanceItem[]>([]);
  const [breaks, setBreaks] = useState<AttendanceBreak[]>([]);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const [selected, setSelected] = useState<DailyAttendanceItem | null>(null);
  const [type, setType] = useState<BreakType>("lunch");
  const [reason, setReason] = useState("");
  const today = useMemo(cairoDate, []);
  const isToday = date === today;

  const load = useCallback(async () => {
    setLoading(true); setError("");
    try {
      const historyPromise = apiRequest<AttendanceBreak[]>("/api/attendance/breaks?workDate=" + encodeURIComponent(date), token);
      if (employeeMode) {
        const [own, history] = await Promise.all([
          apiRequest<DailyAttendanceItem | undefined>("/api/attendance/me", token), historyPromise
        ]);
        setSessions(own ? [own] : []); setBreaks(history);
      } else {
        const [daily, history] = await Promise.all([
          apiRequest<DailyAttendanceResponse>("/api/attendance/daily?workDate=" + encodeURIComponent(date), token), historyPromise
        ]);
        setSessions(daily.sessions); setBreaks(history);
      }
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تحميل بيانات الغداء والاستئذان.");
    } finally { setLoading(false); }
  }, [token, date, employeeMode]);

  useEffect(() => { void load(); }, [load]);

  async function startBreak(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!selected?.id) return;
    setSaving(true); setError(""); setNotice("");
    try {
      await apiRequest<AttendanceBreak>("/api/attendance/" + selected.id + "/breaks/start", token, {
        method: "POST", body: JSON.stringify({ type, reason: reason.trim() || null })
      });
      setSelected(null); setReason(""); setNotice("تم تسجيل الخروج بنجاح."); await load();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تسجيل الخروج.");
    } finally { setSaving(false); }
  }

  async function endBreak(item: AttendanceBreak) {
    setSaving(true); setError(""); setNotice("");
    try {
      await apiRequest<AttendanceBreak>("/api/attendance/" + item.attendanceSessionId + "/breaks/" + item.id + "/end", token, { method: "POST" });
      setNotice("تم تسجيل العودة بنجاح."); await load();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تسجيل العودة.");
    } finally { setSaving(false); }
  }

  const validSessions = sessions.filter(item => item.id && item.checkInUtc);
  const openBreaks = breaks.filter(item => item.status === "open");
  const canRecord = canViewAll || employeeMode;

  return <>
    <div className="breaks-intro">
      <div><p className="eyebrow">إدارة الموارد البشرية</p><h2>الغداء والاستئذان</h2><p className="muted">تسجيل الخروج المؤقت والعودة ومراجعة فترات الغداء والاستئذان.</p></div>
      <div className="breaks-controls">
        <label className="breaks-date"><CalendarDays size={16} /><input aria-label="تاريخ السجل" type="date" value={date} disabled={employeeMode} onChange={event => setDate(event.target.value)} /></label>
        <button className="secondary-button" type="button" onClick={() => void load()} disabled={loading}><RefreshCw size={15} /> تحديث</button>
      </div>
    </div>
    <div className="breaks-stats">
      <div className="breaks-stat"><span><Timer size={17} /></span><div><strong>{loading ? "—" : validSessions.length}</strong><small>{employeeMode ? "جلسة حضورك" : "جلسات الحضور"}</small></div></div>
      <div className="breaks-stat"><span><LogOut size={17} /></span><div><strong>{loading ? "—" : openBreaks.length}</strong><small>خروج مفتوح</small></div></div>
      <div className="breaks-stat"><span><CheckCircle2 size={17} /></span><div><strong>{loading ? "—" : breaks.filter(item => item.status === "completed").length}</strong><small>فترات مكتملة</small></div></div>
    </div>
    {error && <div className="inline-error" role="alert">{error}</div>}
    {notice && <div className="inline-success" role="status">{notice}</div>}
    <section className="panel attendance-list-panel">
      <div className="attendance-toolbar"><div><h3>{employeeMode ? "حالة خروجك اليوم" : "حالة خروج العاملين"}</h3><p>{date} · {validSessions.length} جلسة حضور</p></div></div>
      {loading ? <div className="table-message">جارٍ تحميل السجلات...</div> : validSessions.length === 0 ? (
        <div className="break-empty"><Coffee size={26} /><p>{employeeMode ? "سجّل حضورك أولاً حتى تتمكن من تسجيل الغداء أو الاستئذان." : "لا توجد جلسات حضور في التاريخ المحدد."}</p></div>
      ) : (
        <div className="table-wrap"><table className="employees-table breaks-table">
          <thead><tr>{!employeeMode && <th>العامل</th>}<th>الحضور</th><th>الانصراف</th><th>الفترات</th><th>الإجراء</th></tr></thead>
          <tbody>{validSessions.map(session => {
            const ownBreaks = breaks.filter(item => item.attendanceSessionId === session.id);
            const openBreak = ownBreaks.find(item => item.status === "open");
            const canStart = canRecord && isToday && !session.checkOutUtc && !openBreak;
            return <tr key={session.id}>
              {!employeeMode && <td><strong>{session.employeeName}</strong><small>{session.employeeCode}</small></td>}
              <td>{displayTime(session.checkInUtc)}</td><td>{displayTime(session.checkOutUtc)}</td>
              <td>{ownBreaks.length === 0 ? <span className="muted-action">لا توجد فترات</span> :
                <div className="break-row-actions">{ownBreaks.map(item => <span key={item.id} className={"break-pill " + item.status}>
                  {typeLabels[item.type]} · {statusLabels[item.status]} · {displayTime(item.startedAtUtc)}{item.endedAtUtc ? "–" + displayTime(item.endedAtUtc) : ""}
                </span>)}</div>}</td>
              <td>{openBreak ? <button className="attendance-action" type="button" onClick={() => void endBreak(openBreak)} disabled={saving || !isToday}><LogIn size={14} /> تسجيل العودة</button> :
                canStart ? <button className="attendance-action" type="button" onClick={() => { setSelected(session); setType("lunch"); setReason(""); }}><Coffee size={14} /> تسجيل خروج</button> :
                <span className="muted-action">{session.checkOutUtc ? "تم الانصراف" : !isToday ? "سجل تاريخي" : "غير متاح"}</span>}</td>
            </tr>;
          })}</tbody>
        </table></div>
      )}
    </section>
    <section className="panel quick-panel">
      <div className="panel-heading"><div><h3>تفاصيل الفترات</h3><p>يتم تحديد كون الفترة مدفوعة وفق سياسة أجر العامل.</p></div><Timer size={18} className="panel-muted-icon" /></div>
      {breaks.length === 0 ? <div className="break-empty">لا توجد فترات خروج مسجلة في هذا اليوم.</div> :
        <div className="table-wrap"><table className="employees-table breaks-table">
          <thead><tr>{!employeeMode && <th>العامل</th>}<th>النوع</th><th>البداية</th><th>العودة</th><th>الأجر</th><th>السبب</th></tr></thead>
          <tbody>{breaks.map(item => <tr key={item.id}>
            {!employeeMode && <td><strong>{item.employeeName}</strong><small>{item.employeeCode}</small></td>}
            <td>{typeLabels[item.type]}</td><td>{displayTime(item.startedAtUtc)}</td><td>{displayTime(item.endedAtUtc)}</td>
            <td><span className={item.isPaid ? "break-paid" : "break-unpaid"}>{item.isPaid ? "مدفوع" : "غير مدفوع"}</span></td><td>{item.reason || "—"}</td>
          </tr>)}</tbody>
        </table></div>}
    </section>
    {selected && <div className="modal-backdrop" role="presentation" onMouseDown={event => { if (event.target === event.currentTarget && !saving) setSelected(null); }}>
      <section className="employee-modal break-modal" role="dialog" aria-modal="true" aria-labelledby="break-title">
        <div className="modal-heading"><div><span className="eyebrow">{selected.employeeName}</span><h2 id="break-title">تسجيل خروج مؤقت</h2></div>
          <button type="button" className="icon-button" onClick={() => setSelected(null)} disabled={saving} aria-label="إغلاق">×</button></div>
        <form className="break-form" onSubmit={startBreak}>
          <label htmlFor="break-type">نوع الخروج</label>
          <select id="break-type" value={type} onChange={event => setType(event.target.value as BreakType)}>
            <option value="lunch">غداء</option><option value="personalPermission">استئذان شخصي</option><option value="officialMission">مأمورية رسمية</option><option value="other">خروج آخر</option>
          </select>
          <label htmlFor="break-reason">السبب (اختياري)</label><textarea id="break-reason" value={reason} onChange={event => setReason(event.target.value)} maxLength={500} placeholder="اكتب سبب الخروج إن وجد..." />
          <p className="break-policy-note">سيحدد النظام تلقائياً ما إذا كانت الفترة مدفوعة وفق سياسة أجر العامل.</p>
          <div className="modal-actions"><button type="button" className="secondary-button" onClick={() => setSelected(null)} disabled={saving}>إلغاء</button>
            <button type="submit" className="primary-button" disabled={saving}>{saving ? "جارٍ الحفظ..." : "تأكيد الخروج"}</button></div>
        </form>
      </section>
    </div>}
  </>;
}
