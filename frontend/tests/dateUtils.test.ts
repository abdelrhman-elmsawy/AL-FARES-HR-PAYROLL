import assert from "node:assert/strict";
import { describe, it } from "node:test";
import {
  formatCairoDate,
  formatCairoDateTime,
  formatCairoTime,
  formatCairoTimeInput,
  getCairoBiWeekRange,
  getCairoDate,
  getCairoMonthRange,
  getCairoWeekRange
} from "../src/dateUtils.ts";

describe("dateUtils", () => {
  it("formats UTC midnight in Cairo timezone as the same date in winter (UTC+2)", () => {
    assert.equal(getCairoDate(new Date("2026-01-15T22:30:00Z")), "2026-01-16");
    assert.equal(getCairoDate(new Date("2026-01-15T21:59:59Z")), "2026-01-15");
  });

  it("formats Cairo date using ar-EG locale", () => {
    const formatted = formatCairoDate("2026-01-15T10:00:00Z");
    assert.ok(formatted.length > 0);
    assert.notEqual(formatted, "—");
  });

  it("returns em-dash placeholder for null time and datetime values", () => {
    assert.equal(formatCairoTime(null), "—");
    assert.equal(formatCairoDateTime(null), "—");
    assert.equal(formatCairoTimeInput(null), "");
  });

  it("formats non-null ISO timestamps for time, input time, and datetime in Cairo timezone", () => {
    const iso = "2026-01-15T07:30:00Z"; // 09:30 in Cairo (UTC+2)
    const time = formatCairoTime(iso);
    const inputTime = formatCairoTimeInput(iso);
    const dateTime = formatCairoDateTime(iso);
    assert.ok(time.length > 0 && time !== "—");
    assert.equal(inputTime, "09:30");
    assert.ok(dateTime.length > 0 && dateTime !== "—");
  });

  it("computes Saturday-to-Friday Egyptian work week and previous week ranges", () => {
    // 2026-12-28 is Monday -> Saturday of that week is 2026-12-26, Friday is 2027-01-01
    const ref = new Date("2026-12-28T10:00:00Z");
    assert.deepEqual(getCairoWeekRange(0, ref), { startsOn: "2026-12-26", endsOn: "2027-01-01" });
    assert.deepEqual(getCairoWeekRange(-1, ref), { startsOn: "2026-12-19", endsOn: "2026-12-25" });
    assert.deepEqual(getCairoBiWeekRange(0, ref), { startsOn: "2026-12-19", endsOn: "2027-01-01" });
  });

  it("computes current and previous Cairo month ranges", () => {
    const ref = new Date("2026-03-15T10:00:00Z");
    assert.deepEqual(getCairoMonthRange(0, ref), { startsOn: "2026-03-01", endsOn: "2026-03-31" });
    assert.deepEqual(getCairoMonthRange(-1, ref), { startsOn: "2026-02-01", endsOn: "2026-02-28" });
  });
});
