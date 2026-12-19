# Attendance API — Current Stage

All endpoints require a valid JWT. Company scope is taken from the authenticated user's `company_id` claim; callers cannot submit an arbitrary company ID.

## Manager operations
- `PUT /api/employees/{employeeId}/attendance-pin`
  - Manager only.
  - Sets or resets a six-digit shared-device PIN.
  - Stores only an ASP.NET Identity password hash, never the plain PIN.
  - Five incorrect attempts lock the employee PIN for 15 minutes.

## Staff operations
- `POST /api/attendance/employees/{employeeId}/check-in`
- `POST /api/attendance/employees/{employeeId}/check-out`
  - Manager or Supervisor only.
  - The actor ID and recording source are stored with the event.

## Employee account operations
- `POST /api/attendance/me/check-in`
- `POST /api/attendance/me/check-out`
- `GET /api/attendance/me`
  - Employee role only.
  - Requires the employee account to be linked to an employee record.

## Shared-device operations
- `POST /api/attendance/shared/check-in`
- `POST /api/attendance/shared/check-out`
  - Manager or Supervisor authenticated session plus employee code and six-digit PIN.
  - The server timestamp is used; device-supplied timestamps are not trusted.

Example shared-device request:

```json
{
  "employeeCode": "EMP-001",
  "pin": "123456"
}
```

## Break operations
- `POST /api/attendance/{sessionId}/breaks/start`
- `POST /api/attendance/{sessionId}/breaks/{breakId}/end`
  - Supports lunch, personal permission, official mission, and other.
  - Lunch and personal permission paid status comes from the employee's effective salary policy.
  - Official mission is treated as paid in the current implementation.
  - An attendance session cannot be checked out while a break remains open.

## Daily attendance
- `GET /api/attendance/daily?workDate=YYYY-MM-DD`
  - Manager, Accountant, Supervisor.
  - Returns all active company employees for that date, including employees who have not checked in.

## Current limitations
- Company shifts and employee schedule configuration endpoints/UI are still pending. Until a schedule is configured, check-in is stored, but the system cannot determine late arrival from a planned start time.
- Employee self-service endpoints are ready at API level but require an employee user account linked to an employee record.
- Payroll deduction posting from late minutes and unpaid breaks is not implemented yet.
- Leave requests, overtime approvals, and financial ledger/payroll workflows remain pending.

## Audit and timestamps
- All attendance event timestamps are server-generated UTC.
- Company schedules are resolved using the configured IANA timezone, defaulting to `Africa/Cairo`.
- Attendance events and break records are append-oriented; the original event remains traceable.
