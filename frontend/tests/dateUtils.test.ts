import assert from "node:assert/strict";
import { describe, it } from "node:test";
import {
  formatCairoDate,
  formatCairoDateTime,
  formatCairoTime,
  getCairoDate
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
  });

  it("formats non-null ISO timestamps for time and datetime in Cairo timezone", () => {
    const iso = "2026-01-15T10:30:00Z";
    const time = formatCairoTime(iso);
    const dateTime = formatCairoDateTime(iso);
    assert.ok(time.length > 0 && time !== "—");
    assert.ok(dateTime.length > 0 && dateTime !== "—");
  });
});
