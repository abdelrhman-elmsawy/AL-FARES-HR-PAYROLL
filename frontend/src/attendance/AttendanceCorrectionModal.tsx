import { FormEvent, useEffect, useState } from "react";
import { Clock3, History, X } from "lucide-react";
import { ApiError, apiRequest } from "../api";
import { AttendanceEventHistoryItem, DailyAttendanceItem } from "../attendanceTypes";
import { formatCairoDateTime, formatCairoTimeInput } from "../dateUtils";

type AttendanceCorrectionModalProps = {
  token: string;
  item: DailyAttendanceItem;
  workDate: string;
  onClose: () => void;
  onSaved: (message: string) => Promise<void>;
};

function isCheckOutNextDay(item: DailyAttendanceItem, workDate: string): boolean {
  if (!item.checkOutUtc) return false;
  const parts = new Intl.DateTimeFormat("en-CA", {
    timeZone: "Africa/Cairo",
    year: "numeric",
    month: "2-digit",
    day: "2-digit"
  }).formatToParts(new Date(item.checkOutUtc));
  const values = Object.fromEntries(parts.map((part) => [part.type, part.value]));
  const checkOutCairoDate = `${values.year}-${values.month}-${values.day}`;
  return checkOutCairoDate > workDate;
}

const sourceLabels: Record<AttendanceEventHistoryItem["source"], string> = {
  employeeAccount: "حساب العامل",
  sharedDevicePin: "جهاز الحضور (PIN)",
  supervisor: "مشرف",
  administrator: "مدير النظام"
};

export function AttendanceCorrectionModal({
  token,
  item,
  workDate,
  onClose,
  onSaved
}: AttendanceCorrectionModalProps) {
  const isManualNew = item.id === null;
  const [checkInTime, setCheckInTime] = useState(() =>
    isManualNew ? (item.scheduledStartLocal?.slice(0, 5) ?? "09:00") : formatCairoTimeInput(item.checkInUtc)
  );
  const [checkOutTime, setCheckOutTime] = useState(() =>
    isManualNew ? (item.scheduledEndLocal?.slice(0, 5) ?? "") : formatCairoTimeInput(item.checkOutUtc)
  );
  const [checkOutNextDay, setCheckOutNextDay] = useState(() => isCheckOutNextDay(item, workDate));
  const [clearCheckOut, setClearCheckOut] = useState(false);
  const [reason, setReason] = useState("");
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");
  const [events, setEvents] = useState<AttendanceEventHistoryItem[]>([]);
  const [eventsLoading, setEventsLoading] = useState(!isManualNew);

  useEffect(() => {
    if (!item.id) return;
    let active = true;
    setEventsLoading(true);
    apiRequest<AttendanceEventHistoryItem[]>(`/api/attendance/${item.id}/events`, token)
      .then((data) => {
        if (active) setEvents(data);
      })
      .catch(() => {
        if (active) setEvents([]);
      })
      .finally(() => {
        if (active) setEventsLoading(false);
      });
    return () => {
      active = false;
    };
  }, [item.id, token]);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const trimmedReason = reason.trim();
    if (!trimmedReason) {
      setError("يجب كتابة سبب واضح للتعديل أو التسجيل اليدوي.");
      return;
    }
    if (!checkInTime) {
      setError("وقت الحضور مطلوب.");
      return;
    }

    setSaving(true);
    setError("");
    try {
      if (isManualNew) {
        await apiRequest(`/api/attendance/employees/${item.employeeId}/manual`, token, {
          method: "POST",
          body: JSON.stringify({
            workDate,
            checkInLocalTime: `${checkInTime}:00`,
            checkOutLocalTime: checkOutTime ? `${checkOutTime}:00` : null,
            checkOutNextDay: Boolean(checkOutTime && checkOutNextDay),
            reason: trimmedReason
          })
        });
        await onSaved(`تم تسجيل حضور يدوي للعامل ${item.employeeName} بتاريخ ${workDate}.`);
      } else {
        await apiRequest(`/api/attendance/${item.id}`, token, {
          method: "PATCH",
          body: JSON.stringify({
            checkInLocalTime: `${checkInTime}:00`,
            checkOutLocalTime: !clearCheckOut && checkOutTime ? `${checkOutTime}:00` : null,
            checkOutNextDay: Boolean(!clearCheckOut && checkOutTime && checkOutNextDay),
            clearCheckOut,
            reason: trimmedReason
          })
        });
        await onSaved(`تم تعديل أوقات الحضور للعامل ${item.employeeName} وتحديث حالة التأخير وسجل المراجعة.`);
      }
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "تعذر حفظ التعديل.");
    } finally {
      setSaving(false);
    }
  }

  return (
    <div
      className="modal-backdrop"
      role="presentation"
      onMouseDown={(event) => {
        if (event.target === event.currentTarget && !saving) onClose();
      }}
    >
      <section
        className="employee-modal attendance-correction-modal"
        role="dialog"
        aria-modal="true"
        aria-labelledby="attendance-correction-title"
      >
        <div className="modal-heading">
          <div>
            <span className="eyebrow">{item.employeeName} · {item.employeeCode} · {workDate}</span>
            <h2 id="attendance-correction-title">
              {isManualNew ? "تسجيل حضور / انصراف يدوي" : "تعديل وقت الحضور والانصراف"}
            </h2>
          </div>
          <button
            type="button"
            className="icon-button"
            onClick={onClose}
            disabled={saving}
            aria-label="إغلاق"
          >
            <X size={18} />
          </button>
        </div>

        <form className="employee-form" onSubmit={submit}>
          <div className="form-grid">
            <div className="form-field">
              <label htmlFor="att-checkin-time">وقت الحضور (بتوقيت القاهرة) *</label>
              <input
                id="att-checkin-time"
                type="time"
                value={checkInTime}
                onChange={(event) => setCheckInTime(event.target.value)}
                required
              />
            </div>
            <div className="form-field">
              <label htmlFor="att-checkout-time">وقت الانصراف (اختياري)</label>
              <input
                id="att-checkout-time"
                type="time"
                value={clearCheckOut ? "" : checkOutTime}
                disabled={clearCheckOut}
                onChange={(event) => setCheckOutTime(event.target.value)}
              />
            </div>
          </div>

          <div className="policy-checkboxes attendance-modal-flags">
            <label>
              <input
                type="checkbox"
                checked={checkOutNextDay}
                disabled={clearCheckOut || !checkOutTime}
                onChange={(event) => setCheckOutNextDay(event.target.checked)}
              />
              الانصراف في اليوم التالي (وردية ليلية)
            </label>
            {!isManualNew && item.checkOutUtc && (
              <label>
                <input
                  type="checkbox"
                  checked={clearCheckOut}
                  onChange={(event) => setClearCheckOut(event.target.checked)}
                />
                إعادة فتح الجلسة (مسح وقت الانصراف)
              </label>
            )}
          </div>

          <div className="form-field" style={{ marginTop: 12 }}>
            <label htmlFor="att-correction-reason">سبب التعديل أو التسجيل اليدوي *</label>
            <input
              id="att-correction-reason"
              value={reason}
              onChange={(event) => setReason(event.target.value)}
              maxLength={500}
              required
              placeholder="مثال: نسيت تسجيل حضور العامل صباحًا، أو تصحيح وقت الانصراف الفعلي..."
            />
          </div>

          <p className="field-hint">
            <Clock3 size={13} style={{ verticalAlign: "middle", marginLeft: 4 }} />
            يتم إعادة حساب حالة التأخير تلقائيًا وفق الوردية وفترة السماح، مع حفظ القيم الأصلية في سجل المراجعة.
          </p>

          {!isManualNew && (
            <div className="attendance-history-box">
              <div className="attendance-history-title">
                <History size={14} /> سجل حركات وتعديلات الجلسة
              </div>
              {eventsLoading ? (
                <small className="muted">جارٍ تحميل سجل الحركات...</small>
              ) : events.length === 0 ? (
                <small className="muted">لا توجد أحداث مسجلة.</small>
              ) : (
                <ul className="attendance-events-list">
                  {events.map((ev) => (
                    <li key={ev.id}>
                      <strong>{ev.eventType === "checkIn" ? "حضور" : "انصراف"}</strong>
                      <span>{formatCairoDateTime(ev.occurredAtUtc)}</span>
                      <span className="event-source">{sourceLabels[ev.source]}</span>
                      {ev.correctionReason && <small>السبب: {ev.correctionReason}</small>}
                    </li>
                  ))}
                </ul>
              )}
            </div>
          )}

          {error && <div className="inline-error" role="alert">{error}</div>}

          <div className="modal-actions">
            <button type="button" className="secondary-button" onClick={onClose} disabled={saving}>
              إلغاء
            </button>
            <button type="submit" className="primary-button" disabled={saving}>
              {saving ? "جارٍ الحفظ..." : isManualNew ? "حفظ السجل اليدوي" : "حفظ التعديل"}
            </button>
          </div>
        </form>
      </section>
    </div>
  );
}
