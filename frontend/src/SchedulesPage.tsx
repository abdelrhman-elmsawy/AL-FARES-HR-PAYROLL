import { FormEvent, useCallback, useEffect, useState } from "react";
import { CalendarDays, Clock3, Plus, RefreshCw, Save, Settings2 } from "lucide-react";
import { apiRequest, ApiError } from "./api";

type WorkShift = {
  id: string;
  code: string;
  name: string;
  startTime: string;
  endTime: string;
  expectedPaidHours: number;
  isOvernight: boolean;
  isActive: boolean;
  effectiveFrom: string;
  effectiveTo: string | null;
};

type CompanyScheduleDay = {
  dayOfWeek: number;
  isWorkDay: boolean;
  workShiftId: string | null;
};

type CompanyScheduleResponse = {
  effectiveDate: string;
  days: CompanyScheduleDay[];
};

type ScheduleFormDay = {
  dayOfWeek: number;
  isWorkDay: boolean;
  workShiftId: string;
};

type ShiftForm = {
  code: string;
  name: string;
  startTime: string;
  endTime: string;
  expectedPaidHours: string;
  isOvernight: boolean;
};

const DAY_NAMES = ["الأحد", "الاثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت"];

function cairoDate() {
  const parts = new Intl.DateTimeFormat("en-CA", {
    timeZone: "Africa/Cairo", year: "numeric", month: "2-digit", day: "2-digit"
  }).formatToParts(new Date());
  const map = Object.fromEntries(parts.map(part => [part.type, part.value]));
  return `${map.year}-${map.month}-${map.day}`;
}

const blankShift: ShiftForm = {
  code: "",
  name: "",
  startTime: "08:00",
  endTime: "17:00",
  expectedPaidHours: "8",
  isOvernight: false
};

export default function SchedulesPage({ token, canManage }: { token: string; canManage: boolean }) {
  const [effectiveFrom, setEffectiveFrom] = useState(cairoDate);
  const [shifts, setShifts] = useState<WorkShift[]>([]);
  const [days, setDays] = useState<ScheduleFormDay[]>([]);
  const [shiftForm, setShiftForm] = useState<ShiftForm>(blankShift);
  const [showShiftForm, setShowShiftForm] = useState(false);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [creatingShift, setCreatingShift] = useState(false);
  const [updatingShiftId, setUpdatingShiftId] = useState("");
  const [editingShiftId, setEditingShiftId] = useState<string | null>(null);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");

  const load = useCallback(async () => {
    setLoading(true);
    setError("");
    try {
      const [shiftData, scheduleData] = await Promise.all([
        apiRequest<WorkShift[]>("/api/settings/shifts", token),
        apiRequest<CompanyScheduleResponse>(`/api/settings/company-work-schedule?effectiveDate=${encodeURIComponent(effectiveFrom)}`, token)
      ]);
      setShifts(shiftData);
      const scheduledDays = new Map(scheduleData.days.map(day => [day.dayOfWeek, day]));
      setDays(Array.from({ length: 7 }, (_, dayOfWeek) => {
        const current = scheduledDays.get(dayOfWeek);
        return {
          dayOfWeek,
          isWorkDay: current?.isWorkDay ?? false,
          workShiftId: current?.workShiftId ?? ""
        };
      }));
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تحميل إعدادات الورديات.");
    } finally {
      setLoading(false);
    }
  }, [effectiveFrom, token]);

  useEffect(() => { void load(); }, [load]);

  function updateDay(dayOfWeek: number, patch: Partial<ScheduleFormDay>) {
    setDays(current => current.map(day => day.dayOfWeek === dayOfWeek ? { ...day, ...patch } : day));
  }

  async function saveSchedule() {
    setSaving(true);
    setError("");
    setNotice("");
    try {
      const payload = {
        effectiveFrom,
        days: days.map(day => ({
          dayOfWeek: day.dayOfWeek,
          isWorkDay: day.isWorkDay,
          workShiftId: day.isWorkDay && day.workShiftId ? day.workShiftId : null
        }))
      };
      await apiRequest("/api/settings/company-work-schedule", token, {
        method: "PUT",
        body: JSON.stringify(payload)
      });
      setNotice("تم حفظ جدول العمل الأساسي للشركة.");
      await load();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر حفظ جدول العمل.");
    } finally {
      setSaving(false);
    }
  }

  async function createShift(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setCreatingShift(true);
    setError("");
    setNotice("");
    try {
      const isEditing = editingShiftId !== null;
      const payload = {
        code: shiftForm.code.trim(),
        name: shiftForm.name.trim(),
        startTime: `${shiftForm.startTime}:00`,
        endTime: `${shiftForm.endTime}:00`,
        expectedPaidHours: Number(shiftForm.expectedPaidHours),
        isOvernight: shiftForm.isOvernight
      };
      await apiRequest(
        isEditing ? "/api/settings/shifts/" + editingShiftId : "/api/settings/shifts",
        token,
        {
          method: isEditing ? "PUT" : "POST",
          body: JSON.stringify(isEditing ? payload : { ...payload, effectiveFrom, effectiveTo: null })
        }
      );
      setShiftForm(blankShift);
      setEditingShiftId(null);
      setShowShiftForm(false);
      setNotice(isEditing ? "تم تحديث بيانات الوردية." : "تمت إضافة الوردية.");
      await load();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر إنشاء الوردية.");
    } finally {
      setCreatingShift(false);
    }
  }

  function editShift(shift: WorkShift) {
    setEditingShiftId(shift.id);
    setShiftForm({
      code: shift.code,
      name: shift.name,
      startTime: shift.startTime.slice(0, 5),
      endTime: shift.endTime.slice(0, 5),
      expectedPaidHours: String(shift.expectedPaidHours),
      isOvernight: shift.isOvernight
    });
    setShowShiftForm(true);
    setError("");
    setNotice("");
  }

  async function setShiftActive(shift: WorkShift, isActive: boolean) {
    setUpdatingShiftId(shift.id);
    setError("");
    setNotice("");
    try {
      await apiRequest<void>("/api/settings/shifts/" + shift.id + "/status", token, {
        method: "PUT",
        body: JSON.stringify({ isActive })
      });
      setNotice(isActive ? "تم تفعيل الوردية." : "تم تعطيل الوردية.");
      await load();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تغيير حالة الوردية.");
    } finally {
      setUpdatingShiftId("");
    }
  }

  const activeShifts = shifts.filter(shift => shift.isActive);
  const activeWorkDays = days.filter(day => day.isWorkDay).length;

  return (
    <>
      <div className="schedule-intro">
        <div>
          <p className="eyebrow">إعدادات الدوام</p>
          <h2>الورديات وجدول العمل</h2>
          <p className="muted">حدد الورديات الأساسية للشركة وأيام العمل، مع إمكانية تخصيص جدول مستقل لكل عامل لاحقًا.</p>
        </div>
        <div className="schedule-date"><CalendarDays size={16} /><input type="date" value={effectiveFrom} onChange={event => setEffectiveFrom(event.target.value)} /></div>
      </div>

      <div className="schedule-summary">
        <div><span><Clock3 size={17} /></span><strong>{shifts.length}</strong><small>ورديات مسجلة</small></div>
        <div><span><CalendarDays size={17} /></span><strong>{activeWorkDays}</strong><small>أيام عمل أسبوعية</small></div>
        <div><span><Settings2 size={17} /></span><strong>{activeShifts.length}</strong><small>ورديات مفعّلة</small></div>
      </div>

      {error && <div className="inline-error" role="alert">{error}</div>}
      {notice && <div className="inline-success" role="status">{notice}</div>}

      <section className="panel schedule-panel">
        <div className="schedule-panel-heading">
          <div><h3>الورديات المتاحة</h3><p>كل وردية لها وقت بداية ونهاية وعدد ساعات مدفوعة.</p></div>
          {canManage && <button type="button" className="primary-button" onClick={() => {
            setEditingShiftId(null);
            setShiftForm(blankShift);
            setShowShiftForm(value => !value);
          }}>
            <Plus size={16} /> إضافة وردية
          </button>}
        </div>

        {showShiftForm && canManage && (
          <form className="shift-create-form" onSubmit={createShift}>
            <div className="schedule-form-title">{editingShiftId ? "تعديل بيانات الوردية" : "إضافة وردية جديدة"}</div>
            <div className="form-field"><label>كود الوردية *</label><input value={shiftForm.code} onChange={e => setShiftForm({ ...shiftForm, code: e.target.value })} maxLength={40} required placeholder="مثال: MORNING" /></div>
            <div className="form-field"><label>اسم الوردية *</label><input value={shiftForm.name} onChange={e => setShiftForm({ ...shiftForm, name: e.target.value })} maxLength={120} required placeholder="الوردية الصباحية" /></div>
            <div className="form-field"><label>بداية الوردية *</label><input type="time" value={shiftForm.startTime} onChange={e => setShiftForm({ ...shiftForm, startTime: e.target.value })} required /></div>
            <div className="form-field"><label>نهاية الوردية *</label><input type="time" value={shiftForm.endTime} onChange={e => setShiftForm({ ...shiftForm, endTime: e.target.value })} required /></div>
            <div className="form-field"><label>ساعات العمل المدفوعة *</label><input type="number" min="0.25" max="24" step="0.25" value={shiftForm.expectedPaidHours} onChange={e => setShiftForm({ ...shiftForm, expectedPaidHours: e.target.value })} required /></div>
            <label className="shift-checkbox"><input type="checkbox" checked={shiftForm.isOvernight} onChange={e => setShiftForm({ ...shiftForm, isOvernight: e.target.checked })} /> وردية ليلية تعبر منتصف الليل</label>
            <div className="shift-form-actions">
              <button type="button" className="secondary-button" onClick={() => {
                setShowShiftForm(false);
                setEditingShiftId(null);
                setShiftForm(blankShift);
              }} disabled={creatingShift}>إلغاء</button>
              <button type="submit" className="primary-button" disabled={creatingShift}>{creatingShift ? "جارٍ الحفظ..." : editingShiftId ? "حفظ التعديلات" : "حفظ الوردية"}</button>
            </div>
          </form>
        )}

        {loading ? <div className="table-message">جارٍ تحميل الورديات...</div> : shifts.length === 0 ? (
          <div className="schedule-empty"><Clock3 size={24} /><strong>لم تتم إضافة ورديات بعد</strong><p>ابدأ بإنشاء وردية صباحية أو مسائية قبل تحديد أيام العمل.</p></div>
        ) : (
          <div className="shift-cards">
            {shifts.map(shift => (
              <article className={`shift-card ${shift.isActive ? "" : "inactive"}`} key={shift.id}>
                <div><span className="shift-code">{shift.code}</span><strong>{shift.name}</strong></div>
                <div className="shift-time">{shift.startTime.slice(0, 5)} — {shift.endTime.slice(0, 5)}</div>
                <small>{shift.expectedPaidHours} ساعات مدفوعة {shift.isOvernight ? "• ليلية" : ""}</small>
                {!shift.isActive && <span className="shift-inactive-label">غير مفعّلة</span>}
                {canManage && <button
                  type="button"
                  className="secondary-button"
                  disabled={updatingShiftId === shift.id}
                  onClick={() => editShift(shift)}
                >تعديل الوردية</button>}
                {canManage && <button
                  type="button"
                  className="secondary-button"
                  disabled={updatingShiftId === shift.id}
                  onClick={() => void setShiftActive(shift, !shift.isActive)}
                >
                  {updatingShiftId === shift.id ? "جارٍ التحديث..." : shift.isActive ? "تعطيل الوردية" : "تفعيل الوردية"}
                </button>}
              </article>
            ))}
          </div>
        )}
      </section>

      <section className="panel schedule-panel">
        <div className="schedule-panel-heading">
          <div><h3>جدول العمل الأساسي للشركة</h3><p>أي عامل ليس لديه استثناء فردي يرث جدول الشركة.</p></div>
          <span className="schedule-effective">ساري من {effectiveFrom}</span>
        </div>
        {loading ? <div className="table-message">جارٍ تحميل جدول العمل...</div> : (
          <>
            <div className="company-schedule-table">
              {days.map(day => (
                <div className="company-schedule-row" key={day.dayOfWeek}>
                  <strong>{DAY_NAMES[day.dayOfWeek]}</strong>
                  <label className="schedule-toggle">
                    <input type="checkbox" checked={day.isWorkDay} disabled={!canManage} onChange={event => updateDay(day.dayOfWeek, {
                      isWorkDay: event.target.checked,
                      workShiftId: event.target.checked ? (day.workShiftId || activeShifts[0]?.id || "") : ""
                    })} />
                    <span>{day.isWorkDay ? "يوم عمل" : "راحة أسبوعية"}</span>
                  </label>
                  {day.isWorkDay ? (
                    <select value={day.workShiftId} disabled={!canManage} onChange={event => updateDay(day.dayOfWeek, { workShiftId: event.target.value })}>
                      <option value="">اختر الوردية</option>
                      {activeShifts.map(shift => <option key={shift.id} value={shift.id}>{shift.name} ({shift.startTime.slice(0,5)}–{shift.endTime.slice(0,5)})</option>)}
                    </select>
                  ) : <span className="schedule-rest-label">لا توجد وردية</span>}
                </div>
              ))}
            </div>
            {canManage && <div className="schedule-save-row">
              <span>تغييرات جدول الشركة ستسري من التاريخ المحدد.</span>
              <button type="button" className="primary-button" onClick={() => void saveSchedule()} disabled={saving || activeShifts.length === 0 || days.some(day => day.isWorkDay && !day.workShiftId)}>
                <Save size={16} /> {saving ? "جارٍ الحفظ..." : "حفظ جدول الشركة"}
              </button>
            </div>}
          </>
        )}
      </section>

      <p className="schedule-footnote"><RefreshCw size={14} /> تعديل جدول الدوام لا يغيّر أوقات الوردية المحفوظة مسبقًا في سجلات الحضور السابقة.</p>
    </>
  );
}
