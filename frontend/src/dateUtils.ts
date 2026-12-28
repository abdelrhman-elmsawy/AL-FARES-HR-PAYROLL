const CAIRO_TIME_ZONE = "Africa/Cairo";

export function getCairoDate(date: Date = new Date()): string {
  const parts = new Intl.DateTimeFormat("en-CA", {
    timeZone: CAIRO_TIME_ZONE,
    year: "numeric",
    month: "2-digit",
    day: "2-digit"
  }).formatToParts(date);
  const values = Object.fromEntries(parts.map((part) => [part.type, part.value]));
  return `${values.year}-${values.month}-${values.day}`;
}

export function formatCairoDate(value: string): string {
  return new Intl.DateTimeFormat("ar-EG", {
    timeZone: CAIRO_TIME_ZONE,
    year: "numeric",
    month: "2-digit",
    day: "2-digit"
  }).format(new Date(value));
}

export function formatCairoTime(value: string | null): string {
  if (!value) return "—";
  return new Intl.DateTimeFormat("ar-EG", {
    timeZone: CAIRO_TIME_ZONE,
    hour: "2-digit",
    minute: "2-digit"
  }).format(new Date(value));
}

export function formatCairoTimeInput(value: string | null): string {
  if (!value) return "";
  const parts = new Intl.DateTimeFormat("en-GB", {
    timeZone: CAIRO_TIME_ZONE,
    hour: "2-digit",
    minute: "2-digit",
    hour12: false
  }).formatToParts(new Date(value));
  const values = Object.fromEntries(parts.map((part) => [part.type, part.value]));
  const hour = values.hour === "24" ? "00" : values.hour;
  return `${hour}:${values.minute}`;
}

export function formatCairoDateTime(value: string | null): string {
  if (!value) return "—";
  return new Intl.DateTimeFormat("ar-EG", {
    timeZone: CAIRO_TIME_ZONE,
    dateStyle: "medium",
    timeStyle: "short"
  }).format(new Date(value));
}

function addDaysIso(isoDate: string, days: number): string {
  const [year, month, day] = isoDate.split("-").map(Number);
  const utcDate = new Date(Date.UTC(year, month - 1, day + days));
  return utcDate.toISOString().slice(0, 10);
}

/**
 * Returns an Egyptian work week range (Saturday -> Friday) in ISO YYYY-MM-DD format.
 * offsetWeeks = 0 is the current Cairo week; -1 is last week.
 */
export function getCairoWeekRange(offsetWeeks = 0, reference: Date = new Date()): { startsOn: string; endsOn: string } {
  const todayIso = getCairoDate(reference);
  const [year, month, day] = todayIso.split("-").map(Number);
  const dow = new Date(Date.UTC(year, month - 1, day)).getUTCDay(); // 0=Sun..6=Sat
  const daysSinceSaturday = (dow + 1) % 7;
  const startsOn = addDaysIso(todayIso, -daysSinceSaturday + offsetWeeks * 7);
  const endsOn = addDaysIso(startsOn, 6);
  return { startsOn, endsOn };
}

export function getCairoBiWeekRange(offsetPeriods = 0, reference: Date = new Date()): { startsOn: string; endsOn: string } {
  const week = getCairoWeekRange(offsetPeriods * 2, reference);
  return { startsOn: addDaysIso(week.startsOn, -7), endsOn: week.endsOn };
}

export function getCairoMonthRange(offsetMonths = 0, reference: Date = new Date()): { startsOn: string; endsOn: string } {
  const todayIso = getCairoDate(reference);
  const [year, month] = todayIso.split("-").map(Number);
  const first = new Date(Date.UTC(year, month - 1 + offsetMonths, 1));
  const last = new Date(Date.UTC(first.getUTCFullYear(), first.getUTCMonth() + 1, 0));
  return {
    startsOn: first.toISOString().slice(0, 10),
    endsOn: last.toISOString().slice(0, 10)
  };
}
