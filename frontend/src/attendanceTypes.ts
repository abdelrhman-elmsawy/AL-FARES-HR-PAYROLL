export type DailyAttendanceItem = {
  id: string | null;
  employeeId: string;
  employeeCode: string;
  employeeName: string;
  workDate: string;
  checkInUtc: string | null;
  checkOutUtc: string | null;
  status: "present" | "late" | "absent" | "leave" | "holiday" | "restDay" | "incomplete" | null;
  checkInSource: "employeeAccount" | "sharedDevicePin" | "supervisor" | "administrator" | null;
  checkOutSource: "employeeAccount" | "sharedDevicePin" | "supervisor" | "administrator" | null;
  scheduledStartLocal: string | null;
  scheduledEndLocal: string | null;
  openBreakCount: number;
  completedBreakCount: number;
  notes?: string | null;
};

export type AttendanceEventHistoryItem = {
  id: string;
  eventType: "checkIn" | "checkOut";
  occurredAtUtc: string;
  source: "employeeAccount" | "sharedDevicePin" | "supervisor" | "administrator";
  recordedByUserId: string | null;
  correctionReason: string | null;
};

export type DailyAttendanceResponse = {
  workDate: string;
  sessions: DailyAttendanceItem[];
};

export type AttendanceResult = {
  id: string;
  employeeId: string;
  employeeName: string;
  workDate: string;
  checkInUtc: string | null;
  checkOutUtc: string | null;
  status: DailyAttendanceItem["status"];
  checkInSource: DailyAttendanceItem["checkInSource"];
  checkOutSource: DailyAttendanceItem["checkOutSource"];
  scheduledStartLocal: string | null;
  scheduledEndLocal: string | null;
};
