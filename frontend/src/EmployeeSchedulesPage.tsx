import { useCallback, useEffect, useMemo, useState } from "react";
import { CalendarDays, Clock3, RefreshCw, Save, UserRound } from "lucide-react";
import { ApiError, apiRequest, Employee } from "./api";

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
  shiftCode: string | null;
  shiftName: string | null;
  startTime: string | null;
  endTime: string | null;
  expectedPaidHours: number | null;
};

type CompanyScheduleResponse = {
  effectiveDate: string;
  days: CompanyScheduleDay[];
};

type EmployeeScheduleDay = {
  dayOfWeek: number;
  isRestDay: boolean;
  workShiftId: string | null;
  shiftCode: string | null;
  shiftName: string | null;
  startTime: string;
  endTime: string;
  expectedPaidHours: number;
  effectiveFrom: string;
  effectiveTo: string | null;
};

type EmployeeScheduleResponse = {
  employeeId: string;
  effectiveDate: string;
  overrides: EmployeeScheduleDay[];
};

type ScheduleFormDay = {
  dayOfWeek: number;
  isRestDay: boolean;
  workShiftId: string;
  startTime: string;
  endTime: string;
  expectedPaidHours: string;
  isOvernight: boolean;
};

const DAY_NAMES = ["الأحد", "الاثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت"];

function cairoDate() {
  const parts = new Intl.DateTimeFormat("en-CA", {
    timeZone: "Africa/Cairo",
    year: "numeric",
    month: "2-digit",
    day: "2-digit"
  }).formatToParts(new Date());
  const values = Object.fromEntries(parts.map(part => [part.type, part.value]));
  return values.year + "-" + values.month + "-" + values.day;
}

function timeInput(value: string | null | undefined, fallback: string) {
  return value ? value.slice(0, 5) : fallback;
}

function buildWeek(
  companyDays: CompanyScheduleDay[],
  overrides: EmployeeScheduleDay[],
  shifts: WorkShift[]
): ScheduleFormDay[] {
  const companyByDay = new Map(companyDays.map(day => [day.dayOfWeek, day]));
  const overridesByDay = new Map(overrides.map(day => [day.dayOfWeek, day]));

  return Array.from({ length: 7 }, (_, dayOfWeek) => {
    const companyDay = companyByDay.get(dayOfWeek);
    const override = overridesByDay.get(dayOfWeek);
    const shiftId = override ? (override.workShiftId ?? "") : (companyDay?.workShiftId ?? "");
    const shift = shifts.find(item => item.id === shiftId);
    const isRestDay = override ? override.isRestDay : !(companyDay?.isWorkDay ?? false);
    const startTime = timeInput(override?.startTime ?? companyDay?.startTime ?? shift?.startTime, "08:00");
    const endTime = timeInput(override?.endTime ?? companyDay?.endTime ?? shift?.endTime, "17:00");

    return {
      dayOfWeek,
      isRestDay,
      workShiftId: isRestDay ? "" : shiftId,
      startTime,
      endTime,
      expectedPaidHours: String(
        override?.expectedPaidHours ?? companyDay?.expectedPaidHours ?? shift?.expectedPaidHours ?? 8
      ),
      isOvernight: shift?.isOvernight ?? (!isRestDay && endTime <= startTime)
    };
  });
}

export default function EmployeeSchedulesPage({
  token,
  canManage
}: {
  token: string;
  canManage: boolean;
}) {
  const [effectiveFrom, setEffectiveFrom] = useState(cairoDate);
  const [employees, setEmployees] = useState<Employee[]>([]);
  const [selectedEmployeeId, setSelectedEmployeeId] = useState("");
  const [shifts, setShifts] = useState<WorkShift[]>([]);
  const [days, setDays] = useState<ScheduleFormDay[]>([]);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");

  const activeShifts = useMemo(
    () => shifts.filter(shift =>
      shift.isActive &&
      shift.effectiveFrom <= effectiveFrom &&
      (!shift.effectiveTo || shift.effectiveTo >= effectiveFrom)
    ),
    [shifts, effectiveFrom]
  );

  const selectedEmployee = employees.find(employee => employee.id === selectedEmployeeId);
  const workingDays = days.filter(day => !day.isRestDay).length;
  const restDays = days.filter(day => day.isRestDay).length;

  const load = useCallback(async (preserveNotice = false) => {
    setLoading(true);
    setError("");
    if (!preserveNotice) setNotice("");

    try {
      const [employeeData, shiftData, companySchedule] = await Promise.all([
        apiRequest<Employee[]>("/api/employees", token),
        apiRequest<WorkShift[]>("/api/settings/shifts", token),
        apiRequest<CompanyScheduleResponse>(
          "/api/settings/company-work-schedule?effectiveDate=" + encodeURIComponent(effectiveFrom),
          token
        )
      ]);

      const activeEmployees = employeeData.filter(employee => employee.status === "active");
      const availableShifts = shiftData.filter(shift => shift.isActive);
      setEmployees(activeEmployees);
      setShifts(availableShifts);

      const selected = activeEmployees.find(employee => employee.id === selectedEmployeeId) ?? activeEmployees[0];
      if (!selected) {
        setSelectedEmployeeId("");
        setDays([]);
        return;
      }

      if (selected.id !== selectedEmployeeId) setSelectedEmployeeId(selected.id);

      const employeeSchedule = await apiRequest<EmployeeScheduleResponse>(
        "/api/employees/" + selected.id + "/work-schedule?effectiveDate=" + encodeURIComponent(effectiveFrom),
        token
      );

      setDays(buildWeek(companySchedule.days, employeeSchedule.overrides, availableShifts));
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر تحميل جدول العامل.");
    } finally {
      setLoading(false);
    }
  }, [effectiveFrom, selectedEmployeeId, token]);

  useEffect(() => {
    void load();
  }, [load]);

  function updateDay(dayOfWeek: number, patch: Partial<ScheduleFormDay>) {
    setDays(current => current.map(day =>
      day.dayOfWeek === dayOfWeek ? { ...day, ...patch } : day
    ));
  }

  function validateDays() {
    for (const day of days) {
      if (day.isRestDay || day.workShiftId) continue;
      const hours = Number(day.expectedPaidHours);
      if (!day.startTime || !day.endTime || !Number.isFinite(hours) || hours <= 0 || hours > 24) {
        return "راجع مواعيد وساعات العمل ليوم " + DAY_NAMES[day.dayOfWeek] + ".";
      }
      if (!day.isOvernight && day.endTime <= day.startTime) {
        return "نهاية وردية يوم " + DAY_NAMES[day.dayOfWeek] + " يجب أن تكون بعد بدايتها، أو فعّل خيار الوردية الليلية.";
      }
    }
    return "";
  }

  async function saveSchedule() {
    if (!selectedEmployeeId) return;
    const validationMessage = validateDays();
    if (validationMessage) {
      setError(validationMessage);
      return;
    }

    setSaving(true);
    setError("");
    setNotice("");

    try {
      await apiRequest("/api/employees/" + selectedEmployeeId + "/work-schedule", token, {
        method: "PUT",
        body: JSON.stringify({
          effectiveFrom,
          days: days.map(day => ({
            dayOfWeek: day.dayOfWeek,
            isRestDay: day.isRestDay,
            workShiftId: day.isRestDay || !day.workShiftId ? null : day.workShiftId,
            startTime: !day.isRestDay && !day.workShiftId ? day.startTime + ":00" : null,
            endTime: !day.isRestDay && !day.workShiftId ? day.endTime + ":00" : null,
            expectedPaidHours: !day.isRestDay && !day.workShiftId ? Number(day.expectedPaidHours) : null,
            isOvernight: !day.isRestDay && !day.workShiftId ? day.isOvernight : null
          }))
        })
      });

      await load(true);
      setNotice("تم حفظ جدول العامل الفردي بنجاح.");
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر حفظ جدول العامل.");
    } finally {
      setSaving(false);
    }
  }

  return (
    <>
      <div className="employee-schedule-intro">
        <div>
          <p className="eyebrow">الموارد البشرية</p>
          <h2>جداول العاملين</h2>
          <p className="muted">خصّص أيام العمل والورديات لكل عامل، مع الاحتفاظ بجدول الشركة كقيمة مبدئية.</p>
        </div>
        <div className="employee-schedule-controls">
          <label className="employee-schedule-date">
            <CalendarDays size={16} />
            <span>ساري من</span>
            <input type="date" value={effectiveFrom} onChange={event => setEffectiveFrom(event.target.value)} />
          </label>
          <button type="button" className="secondary-button" onClick={() => void load()} disabled={loading}>
            <RefreshCw size={15} /> تحديث
          </button>
        </div>
      </div>

      <section className="panel employee-schedule-selector">
        <div className="employee-schedule-employee-icon"><UserRound size={20} /></div>
        <div className="employee-schedule-employee-field">
          <label htmlFor="employee-schedule-employee">اختر العامل</label>
          <select
            id="employee-schedule-employee"
            value={selectedEmployeeId}
            onChange={event => setSelectedEmployeeId(event.target.value)}
            disabled={loading || employees.length === 0}
          >
            {employees.length === 0 && <option value="">لا يوجد عامل نشط</option>}
            {employees.map(employee => (
              <option key={employee.id} value={employee.id}>
                {employee.fullName} — {employee.employeeCode}
              </option>
            ))}
          </select>
        </div>
        {selectedEmployee && (
          <div className="employee-schedule-identity">
            <strong>{selectedEmployee.fullName}</strong>
            <span>الكود الوظيفي: {selectedEmployee.employeeCode}</span>
          </div>
        )}
      </section>

      <div className="schedule-summary employee-schedule-summary">
        <div><span><CalendarDays size={17} /></span><strong>{workingDays}</strong><small>أيام عمل أسبوعية</small></div>
        <div><span><Clock3 size={17} /></span><strong>{restDays}</strong><small>أيام راحة أسبوعية</small></div>
        <div><span><UserRound size={17} /></span><strong>{selectedEmployee ? 1 : 0}</strong><small>عامل محدد</small></div>
      </div>

      {error && <div className="inline-error" role="alert">{error}</div>}
      {notice && <div className="inline-success" role="status">{notice}</div>}

      <section className="panel employee-schedule-panel">
        <div className="schedule-panel-heading">
          <div>
            <h3>التوزيع الأسبوعي للعامل</h3>
            <p>يمكن اختيار وردية من الورديات المسجلة أو تحديد مواعيد خاصة للعامل.</p>
          </div>
          <span className="schedule-effective">ساري من {effectiveFrom}</span>
        </div>

        {loading ? (
          <div className="table-message">جارٍ تحميل بيانات العامل والجدول...</div>
        ) : employees.length === 0 ? (
          <div className="schedule-empty">
            <UserRound size={24} />
            <strong>لا يوجد عامل نشط لعرض جدوله</strong>
            <p>أضف عاملًا وفعّل حالته أولًا من شاشة إدارة العاملين.</p>
          </div>
        ) : (
          <>
            <div className="employee-schedule-table">
              {days.map(day => (
                <div className={"employee-schedule-row " + (day.isRestDay ? "rest" : "")} key={day.dayOfWeek}>
                  <strong className="employee-schedule-day">{DAY_NAMES[day.dayOfWeek]}</strong>
                  <label className="schedule-toggle employee-rest-toggle">
                    <input
                      type="checkbox"
                      checked={day.isRestDay}
                      disabled={!canManage}
                      onChange={event => updateDay(day.dayOfWeek, {
                        isRestDay: event.target.checked
                      })}
                    />
                    <span>يوم راحة</span>
                  </label>

                  {day.isRestDay ? (
                    <span className="schedule-rest-label">لا توجد وردية في يوم الراحة</span>
                  ) : (
                    <div className="employee-schedule-fields">
                      <select
                        value={day.workShiftId}
                        disabled={!canManage}
                        aria-label={"وردية " + DAY_NAMES[day.dayOfWeek]}
                        onChange={event => updateDay(day.dayOfWeek, { workShiftId: event.target.value })}
                      >
                        <option value="">مواعيد مخصصة للعامل</option>
                        {activeShifts.map(shift => (
                          <option key={shift.id} value={shift.id}>
                            {shift.name} ({shift.startTime.slice(0, 5)}–{shift.endTime.slice(0, 5)})
                          </option>
                        ))}
                      </select>

                      {!day.workShiftId && (
                        <div className="employee-custom-hours">
                          <label>من <input type="time" value={day.startTime} disabled={!canManage} onChange={event => updateDay(day.dayOfWeek, { startTime: event.target.value })} /></label>
                          <label>إلى <input type="time" value={day.endTime} disabled={!canManage} onChange={event => updateDay(day.dayOfWeek, { endTime: event.target.value })} /></label>
                          <label>الساعات المدفوعة <input type="number" min="0.25" max="24" step="0.25" value={day.expectedPaidHours} disabled={!canManage} onChange={event => updateDay(day.dayOfWeek, { expectedPaidHours: event.target.value })} /></label>
                          <label className="employee-overnight-toggle">
                            <input type="checkbox" checked={day.isOvernight} disabled={!canManage} onChange={event => updateDay(day.dayOfWeek, { isOvernight: event.target.checked })} />
                            وردية ليلية
                          </label>
                        </div>
                      )}
                    </div>
                  )}
                </div>
              ))}
            </div>

            {canManage ? (
              <div className="schedule-save-row">
                <span>حفظ هذا الجدول ينشئ تخصيصًا فرديًا كاملًا للعامل من التاريخ المحدد.</span>
                <button type="button" className="primary-button" onClick={() => void saveSchedule()} disabled={saving || loading}>
                  <Save size={16} /> {saving ? "جارٍ الحفظ..." : "حفظ جدول العامل"}
                </button>
              </div>
            ) : (
              <p className="schedule-footnote"><Clock3 size={14} /> وضع عرض فقط؛ تعديل الجداول متاح لمدير النظام.</p>
            )}
          </>
        )}
      </section>
    </>
  );
}
