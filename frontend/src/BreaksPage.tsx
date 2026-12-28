import { useCallback, useEffect, useMemo, useState } from "react";
import type { FormEvent } from "react";
import { CalendarDays, CheckCircle2, Coffee, Edit3, LogIn, LogOut, RefreshCw, Timer, X } from "lucide-react";
import { ApiError, apiRequest } from "./api";
import { DailyAttendanceItem, DailyAttendanceResponse } from "./attendanceTypes";
import { formatCairoTime, formatCairoTimeInput, getCairoDate } from "./dateUtils";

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
const cairoDate = getCairoDate;
const displayTime = formatCairoTime;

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
  const [correctingBreak, setCorrectingBreak] = useState<AttendanceBreak | null>(null);
  const [corrType, setCorrType] = useState<BreakType>("lunch");
  const [corrStart, setCorrStart] = useState("");
  const [corrEnd, setCorrEnd] = useState("");
  const [corrNextDay, setCorrNextDay] = useState(false);
  const [corrCancel, setCorrCancel] = useState(false);
  const [corrReason, setCorrReason] = useState("");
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

  function openCorrectBreak(item: AttendanceBreak) {
    setCorrectingBreak(item);
    setCorrType(item.type);
    setCorrStart(formatCairoTimeInput(item.startedAtUtc));
    setCorrEnd(formatCairoTimeInput(item.endedAtUtc));
    setCorrNextDay(false);
    setCorrCancel(false);
    setCorrReason("");
    setError("");
    setNotice("");
  }

  async function submitCorrectBreak(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!correctingBreak) return;
    const trimmed = corrReason.trim();
    if (!trimmed) {
      setError("سبب التصحيح أو الإلغاء مطلوب.");
      return;
    }
    setSaving(true); setError(""); setNotice("");
    try {
      await apiRequest<AttendanceBreak>(
        `/api/attendance/${correctingBreak.attendanceSessionId}/breaks/${correctingBreak.id}`,
        token,
        {
          method: "PATCH",
          body: JSON.stringify({
            type: corrType,
            startedLocalTime: corrStart ? `${corrStart}:00` : null,
            endedLocalTime: !corrCancel && corrEnd ? `${corrEnd}:00` : null,
            endedNextDay: Boolean(!corrCancel && corrEnd && corrNextDay),
            cancelBreak: corrCancel,
            reason: trimmed
          })
        }
      );
      setCorrectingBreak(null);
      setNotice(corrCancel ? "تم إلغاء فترة الخروج وتسجيل ذلك في سجل المراجعة." : "تم تصحيح أوقات فترة الخروج بنجاح.");
      await load();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تصحيح فترة الخروج.");
    } finally { setSaving(false); }
  }

  const validSessions = sessions.filter(item => item.id && item.checkInUtc);
  const openBreaks = breaks.filter(item => item.status === "open");
  const canRecord = canViewAll || employeeMode;

  return <>
    <div className="breaks-intro">
      <div><p className="eyebrow">إدارة الموارد البشرية</p><h2>الغداء والاستئذان</h2><p className="muted">تسجيل الخروج المؤقت والعودة، وتصحيح أو إغلاق الفترات المنسية مع سجل المراجعة.</p></div>
      <div className="breaks-controls">
        <label className="breaks-date"><CalendarDays size={16} /><input aria-label="تاريخ السجل" type="date" value={date} disabled={employeeMode} onChange={event => setDate(event.target.value)} /></label>
        <button className="secondary-button" type="button" onClick={() => void load()} disabled={loading}><RefreshCw size={15} /> تحديث</button>
      </div>
    </div>
    <div className="breaks-stats">
      <div className="breaks-stat"><span><Timer size={17} /></span><div><strong>{loading ? "—" : validSessions.length}</strong><small>{employeeMode ? "جلسة حضورك" : "جلسات الحضور"}</small></div></div>
      <div className="breaks-stat"><span><LogOut size={17} /></span><div><strong>{loading ? "—" : openBreaks.length}</strong><small>خروج مفتوح</small></div></div>
      <div className="breaks-stat"><span><CheckCircle2 size={17} /></span><div><strong>{loading ? "—" : breaks.filter(item => item.status === "completed" || item.status === "corrected").length}</strong><small>فترات مكتملة</small></div></div>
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
              <td>{openBreak ? (
                <div className="attendance-row-actions">
                  {isToday && <button className="attendance-action" type="button" onClick={() => void endBreak(openBreak)} disabled={saving}><LogIn size={14} /> تسجيل العودة</button>}
                  {canViewAll && <button className="attendance-edit-button" type="button" onClick={() => openCorrectBreak(openBreak)}><Edit3 size={14} /> تصحيح / إغلاق</button>}
                </div>
              ) : canStart ? <button className="attendance-action" type="button" onClick={() => { setSelected(session); setType("lunch"); setReason(""); }}><Coffee size={14} /> تسجيل خروج</button> :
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
          <thead><tr>{!employeeMode && <th>العامل</th>}<th>النوع</th><th>البداية</th><th>العودة</th><th>الحالة</th><th>الأجر</th><th>السبب</th>{canViewAll && <th>تصحيح</th>}</tr></thead>
          <tbody>{breaks.map(item => <tr key={item.id}>
            {!employeeMode && <td><strong>{item.employeeName}</strong><small>{item.employeeCode}</small></td>}
            <td>{typeLabels[item.type]}</td><td>{displayTime(item.startedAtUtc)}</td><td>{displayTime(item.endedAtUtc)}</td>
            <td><span className={"break-pill " + item.status}>{statusLabels[item.status]}</span></td>
            <td><span className={item.isPaid ? "break-paid" : "break-unpaid"}>{item.isPaid ? "مدفوع" : "غير مدفوع"}</span></td><td>{item.reason || "—"}</td>
            {canViewAll && <td>
              <button type="button" className="attendance-edit-button" onClick={() => openCorrectBreak(item)}>
                <Edit3 size={14} /> تعديل
              </button>
            </td>}
          </tr>)}</tbody>
        </table></div>}
    </section>

    {selected && <div className="modal-backdrop" role="presentation" onMouseDown={event => { if (event.target === event.currentTarget && !saving) setSelected(null); }}>
      <section className="employee-modal break-modal" role="dialog" aria-modal="true" aria-labelledby="break-title">
        <div className="modal-heading"><div><span className="eyebrow">{selected.employeeName}</span><h2 id="break-title">تسجيل خروج مؤقت</h2></div>
          <button type="button" className="icon-button" onClick={() => setSelected(null)} disabled={saving} aria-label="إغلاق"><X size={18} /></button></div>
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

    {correctingBreak && (
      <div className="modal-backdrop" role="presentation" onMouseDown={event => { if (event.target === event.currentTarget && !saving) setCorrectingBreak(null); }}>
        <section className="employee-modal break-modal" role="dialog" aria-modal="true" aria-labelledby="correct-break-title">
          <div className="modal-heading">
            <div><span className="eyebrow">{correctingBreak.employeeName} · {correctingBreak.workDate}</span><h2 id="correct-break-title">تصحيح / إغلاق فترة خروج</h2></div>
            <button type="button" className="icon-button" onClick={() => setCorrectingBreak(null)} disabled={saving} aria-label="إغلاق"><X size={18} /></button>
          </div>
          <form className="employee-form" onSubmit={submitCorrectBreak}>
            <div className="form-grid">
              <div className="form-field">
                <label htmlFor="corr-break-type">نوع الخروج</label>
                <select id="corr-break-type" value={corrType} disabled={corrCancel} onChange={event => setCorrType(event.target.value as BreakType)}>
                  <option value="lunch">غداء</option><option value="personalPermission">استئذان شخصي</option><option value="officialMission">مأمورية رسمية</option><option value="other">خروج آخر</option>
                </select>
              </div>
              <div className="form-field">
                <label htmlFor="corr-break-start">وقت الخروج (القاهرة)</label>
                <input id="corr-break-start" type="time" value={corrStart} disabled={corrCancel} onChange={event => setCorrStart(event.target.value)} required={!corrCancel} />
              </div>
              <div className="form-field">
                <label htmlFor="corr-break-end">وقت العودة (القاهرة)</label>
                <input id="corr-break-end" type="time" value={corrEnd} disabled={corrCancel} onChange={event => setCorrEnd(event.target.value)} />
              </div>
            </div>
            <div className="policy-checkboxes attendance-modal-flags">
              <label>
                <input type="checkbox" checked={corrNextDay} disabled={corrCancel || !corrEnd} onChange={event => setCorrNextDay(event.target.checked)} />
                العودة في اليوم التالي
              </label>
              <label>
                <input type="checkbox" checked={corrCancel} onChange={event => setCorrCancel(event.target.checked)} />
                إلغاء فترة الخروج بالكامل
              </label>
            </div>
            <div className="form-field" style={{ marginTop: 12 }}>
              <label htmlFor="corr-break-reason">سبب التصحيح / الإلغاء *</label>
              <input id="corr-break-reason" value={corrReason} onChange={event => setCorrReason(event.target.value)} maxLength={500} required placeholder="مثال: نسيان تسجيل العودة من الغداء..." />
            </div>
            <div className="modal-actions">
              <button type="button" className="secondary-button" onClick={() => setCorrectingBreak(null)} disabled={saving}>إلغاء</button>
              <button type="submit" className="primary-button" disabled={saving}>{saving ? "جارٍ الحفظ..." : "حفظ التصحيح"}</button>
            </div>
          </form>
        </section>
      </div>
    )}
  </>;
}
