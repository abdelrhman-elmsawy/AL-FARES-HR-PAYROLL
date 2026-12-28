-- Al Fares HR & Payroll baseline schema.
-- Executed automatically by the local PostgreSQL container on first volume creation.
-- Application code supplies UUID primary keys; all operational timestamps are stored in UTC.

CREATE TABLE IF NOT EXISTS companies (
    "Id" uuid PRIMARY KEY,
    "Name" varchar(180) NOT NULL,
    "CurrencyCode" varchar(3) NOT NULL DEFAULT 'EGP',
    "TimeZoneId" varchar(80) NOT NULL DEFAULT 'Africa/Cairo',
    "CreatedAtUtc" timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS employees (
    "Id" uuid PRIMARY KEY,
    "CompanyId" uuid NOT NULL REFERENCES companies("Id") ON DELETE RESTRICT,
    "EmployeeCode" varchar(30) NOT NULL,
    "FullName" varchar(150) NOT NULL,
    "PhoneNumber" varchar(30),
    "HireDate" date NOT NULL,
    "Status" integer NOT NULL DEFAULT 1,
    "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
    "UpdatedAtUtc" timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT "UQ_employees_company_code" UNIQUE ("CompanyId", "EmployeeCode")
);
CREATE INDEX IF NOT EXISTS "IX_employees_CompanyId_Status" ON employees ("CompanyId", "Status");
CREATE TABLE IF NOT EXISTS work_shifts (
    "Id" uuid PRIMARY KEY,
    "CompanyId" uuid NOT NULL REFERENCES companies("Id") ON DELETE RESTRICT,
    "Code" varchar(40) NOT NULL,
    "Name" varchar(120) NOT NULL,
    "StartTime" time NOT NULL,
    "EndTime" time NOT NULL,
    "ExpectedPaidHours" numeric(5,2) NOT NULL CHECK ("ExpectedPaidHours" > 0),
    "IsOvernight" boolean NOT NULL DEFAULT false,
    "IsActive" boolean NOT NULL DEFAULT true,
    "EffectiveFrom" date NOT NULL,
    "EffectiveTo" date,
    CONSTRAINT "ck_work_shift_time_order" CHECK ("IsOvernight" OR "EndTime" > "StartTime"),
    CONSTRAINT "ck_work_shift_date_range" CHECK ("EffectiveTo" IS NULL OR "EffectiveTo" >= "EffectiveFrom"),
    CONSTRAINT "UQ_work_shifts_company_code" UNIQUE ("CompanyId", "Code")
);

CREATE TABLE IF NOT EXISTS company_work_schedules (
    "Id" uuid PRIMARY KEY,
    "CompanyId" uuid NOT NULL REFERENCES companies("Id") ON DELETE RESTRICT,
    "DayOfWeek" integer NOT NULL CHECK ("DayOfWeek" BETWEEN 0 AND 6),
    "WorkShiftId" uuid REFERENCES work_shifts("Id") ON DELETE RESTRICT,
    "IsWorkDay" boolean NOT NULL,
    "EffectiveFrom" date NOT NULL,
    "EffectiveTo" date,
    CONSTRAINT "ck_company_schedule_date_range" CHECK ("EffectiveTo" IS NULL OR "EffectiveTo" >= "EffectiveFrom"),
    CONSTRAINT "ck_company_workday_has_shift" CHECK (NOT "IsWorkDay" OR "WorkShiftId" IS NOT NULL),
    CONSTRAINT "UQ_company_work_schedules_effective" UNIQUE ("CompanyId", "DayOfWeek", "EffectiveFrom")
);

CREATE TABLE IF NOT EXISTS employee_attendance_pins (
    "Id" uuid PRIMARY KEY,
    "EmployeeId" uuid NOT NULL REFERENCES employees("Id") ON DELETE RESTRICT,
    "PinHash" varchar(512) NOT NULL,
    "IsActive" boolean NOT NULL DEFAULT true,
    "FailedAttempts" integer NOT NULL DEFAULT 0 CHECK ("FailedAttempts" >= 0),
    "LockedUntilUtc" timestamptz,
    "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
    "UpdatedAtUtc" timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT "UQ_employee_attendance_pins_employee" UNIQUE ("EmployeeId")
);

CREATE TABLE IF NOT EXISTS leave_types (
    "Id" uuid PRIMARY KEY,
    "CompanyId" uuid NOT NULL REFERENCES companies("Id") ON DELETE RESTRICT,
    "Name" varchar(100) NOT NULL,
    "IsPaid" boolean NOT NULL,
    "IsActive" boolean NOT NULL DEFAULT true,
    CONSTRAINT "UQ_leave_types_company_name" UNIQUE ("CompanyId", "Name")
);


CREATE TABLE IF NOT EXISTS employee_salary_rules (
    "Id" uuid PRIMARY KEY,
    "EmployeeId" uuid NOT NULL REFERENCES employees("Id") ON DELETE RESTRICT,
    "EffectiveFrom" date NOT NULL,
    "EffectiveTo" date,
    "WageType" integer NOT NULL,
    "MonthlySalary" numeric(12,2),
    "WeeklySalary" numeric(12,2),
    "DailyRate" numeric(12,2),
    "HourlyRate" numeric(12,4),
    "MonthlyDayDivisor" numeric(6,2),
    "WeeklyDayDivisor" numeric(5,2),
    "DailyHours" numeric(5,2),
    "PayCycle" integer NOT NULL DEFAULT 1,
    "LateDeductionMode" integer NOT NULL DEFAULT 1,
    "LateDeductionRate" numeric(12,4),
    "GraceMinutes" integer NOT NULL DEFAULT 0,
    "AbsenceDeductionMode" integer NOT NULL DEFAULT 1,
    "AbsenceDeductionRate" numeric(12,2),
    "OvertimeMode" integer NOT NULL DEFAULT 1,
    "OvertimeRate" numeric(12,4),
    "OvertimeMultiplier" numeric(6,3),
    "LunchIsPaid" boolean NOT NULL DEFAULT false,
    "PersonalPermissionIsPaid" boolean NOT NULL DEFAULT false,
    "RequiresOvertimeApproval" boolean NOT NULL DEFAULT true,
    "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT "ck_salary_rule_date_range" CHECK ("EffectiveTo" IS NULL OR "EffectiveTo" >= "EffectiveFrom"),
    CONSTRAINT "ck_salary_rule_grace_minutes" CHECK ("GraceMinutes" >= 0),
    CONSTRAINT "ck_salary_rule_pay_cycle" CHECK ("PayCycle" IN (1, 2, 3)),
    CONSTRAINT "UQ_salary_rule_employee_effective_from" UNIQUE ("EmployeeId", "EffectiveFrom")
);

CREATE TABLE IF NOT EXISTS employee_work_schedules (
    "Id" uuid PRIMARY KEY,
    "EmployeeId" uuid NOT NULL REFERENCES employees("Id") ON DELETE RESTRICT,
    "DayOfWeek" integer NOT NULL CHECK ("DayOfWeek" BETWEEN 0 AND 6),
    "WorkShiftId" uuid REFERENCES work_shifts("Id") ON DELETE RESTRICT,
    "IsRestDay" boolean NOT NULL DEFAULT false,
    "StartTime" time NOT NULL,
    "EndTime" time NOT NULL,
    "ExpectedPaidHours" numeric(5,2) NOT NULL CHECK ("ExpectedPaidHours" > 0),
    "EffectiveFrom" date NOT NULL,
    "EffectiveTo" date,
    CONSTRAINT "ck_work_schedule_date_range" CHECK ("EffectiveTo" IS NULL OR "EffectiveTo" >= "EffectiveFrom")
);
CREATE UNIQUE INDEX IF NOT EXISTS "IX_employee_work_schedules_employee_day_effective" ON employee_work_schedules ("EmployeeId", "DayOfWeek", "EffectiveFrom");

CREATE TABLE IF NOT EXISTS attendance_sessions (
    "Id" uuid PRIMARY KEY,
    "EmployeeId" uuid NOT NULL REFERENCES employees("Id") ON DELETE RESTRICT,
    "WorkDate" date NOT NULL,
    "ShiftCode" varchar(40),
    "WorkShiftId" uuid REFERENCES work_shifts("Id") ON DELETE RESTRICT,
    "ScheduledStartLocal" time,
    "ScheduledEndLocal" time,
    "ExpectedPaidHours" numeric(5,2),
    "IsOvernightShift" boolean NOT NULL DEFAULT false,
    "Status" integer NOT NULL DEFAULT 7,
    "CheckInUtc" timestamptz,
    "CheckOutUtc" timestamptz,
    "CheckInSource" integer,
    "CheckOutSource" integer,
    "CheckInRecordedByUserId" uuid,
    "CheckOutRecordedByUserId" uuid,
    "Notes" text,
    "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT "ck_attendance_check_out_after_check_in" CHECK ("CheckOutUtc" IS NULL OR "CheckInUtc" IS NULL OR "CheckOutUtc" >= "CheckInUtc")
);
CREATE INDEX IF NOT EXISTS "IX_attendance_sessions_EmployeeId_WorkDate" ON attendance_sessions ("EmployeeId", "WorkDate");
CREATE UNIQUE INDEX IF NOT EXISTS "IX_attendance_sessions_EmployeeId_Open" ON attendance_sessions ("EmployeeId") WHERE "CheckOutUtc" IS NULL;

CREATE TABLE IF NOT EXISTS attendance_events (
    "Id" uuid PRIMARY KEY,
    "AttendanceSessionId" uuid NOT NULL REFERENCES attendance_sessions("Id") ON DELETE RESTRICT,
    "EventType" integer NOT NULL,
    "OccurredAtUtc" timestamptz NOT NULL,
    "Source" integer NOT NULL,
    "RecordedByUserId" uuid,
    "CorrectionReason" varchar(500)
);
CREATE INDEX IF NOT EXISTS "IX_attendance_events_SessionId_OccurredAtUtc" ON attendance_events ("AttendanceSessionId", "OccurredAtUtc");

CREATE TABLE IF NOT EXISTS break_records (
    "Id" uuid PRIMARY KEY,
    "AttendanceSessionId" uuid NOT NULL REFERENCES attendance_sessions("Id") ON DELETE RESTRICT,
    "Type" integer NOT NULL,
    "Status" integer NOT NULL DEFAULT 1,
    "StartedAtUtc" timestamptz NOT NULL,
    "EndedAtUtc" timestamptz,
    "IsPaid" boolean NOT NULL,
    "Reason" varchar(500),
    "RecordedByUserId" uuid,
    CONSTRAINT "ck_break_record_end_after_start" CHECK ("EndedAtUtc" IS NULL OR "EndedAtUtc" >= "StartedAtUtc")
);
CREATE INDEX IF NOT EXISTS "IX_break_records_SessionId_StartedAtUtc" ON break_records ("AttendanceSessionId", "StartedAtUtc");
CREATE UNIQUE INDEX IF NOT EXISTS "IX_break_records_OneOpenPerSession" ON break_records ("AttendanceSessionId") WHERE "Status" = 1;

CREATE TABLE IF NOT EXISTS advance_plans (
    "Id" uuid PRIMARY KEY,
    "CompanyId" uuid NOT NULL REFERENCES companies("Id") ON DELETE RESTRICT,
    "EmployeeId" uuid NOT NULL REFERENCES employees("Id") ON DELETE RESTRICT,
    "TotalAmount" numeric(12,2) NOT NULL CHECK ("TotalAmount" > 0),
    "InstallmentCount" integer NOT NULL CHECK ("InstallmentCount" BETWEEN 1 AND 52),
    "Frequency" integer NOT NULL CHECK ("Frequency" IN (1, 2, 3)),
    "FirstDueDate" date NOT NULL,
    "Status" integer NOT NULL DEFAULT 1,
    "Description" varchar(1000) NOT NULL DEFAULT '',
    "IdempotencyKey" varchar(100),
    "RecordedByUserId" uuid NOT NULL,
    "ApprovedByUserId" uuid,
    "ApprovedAtUtc" timestamptz,
    "CreatedAtUtc" timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX IF NOT EXISTS "IX_advance_plans_CompanyId_EmployeeId" ON advance_plans ("CompanyId", "EmployeeId");
CREATE UNIQUE INDEX IF NOT EXISTS "IX_advance_plans_IdempotencyKey" ON advance_plans ("IdempotencyKey") WHERE "IdempotencyKey" IS NOT NULL;

CREATE TABLE IF NOT EXISTS financial_transactions (
    "Id" uuid PRIMARY KEY,
    "EmployeeId" uuid NOT NULL REFERENCES employees("Id") ON DELETE RESTRICT,
    "Type" integer NOT NULL,
    "Direction" integer NOT NULL,
    "Amount" numeric(12,2) NOT NULL CHECK ("Amount" > 0),
    "Status" integer NOT NULL DEFAULT 1,
    "TransactionDateUtc" timestamptz NOT NULL,
    "Description" varchar(1000) NOT NULL DEFAULT '',
    "IdempotencyKey" varchar(100),
    "RecordedByUserId" uuid NOT NULL,
    "ApprovedByUserId" uuid,
    "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
    "ReversesTransactionId" uuid REFERENCES financial_transactions("Id") ON DELETE RESTRICT,
    "AdvancePlanId" uuid REFERENCES advance_plans("Id") ON DELETE RESTRICT,
    "InstallmentNumber" integer
);
CREATE INDEX IF NOT EXISTS "IX_financial_transactions_EmployeeId_TransactionDateUtc" ON financial_transactions ("EmployeeId", "TransactionDateUtc");
CREATE UNIQUE INDEX IF NOT EXISTS "IX_financial_transactions_IdempotencyKey" ON financial_transactions ("IdempotencyKey") WHERE "IdempotencyKey" IS NOT NULL;
CREATE UNIQUE INDEX IF NOT EXISTS "IX_financial_transactions_ReversesTransactionId" ON financial_transactions ("ReversesTransactionId") WHERE "ReversesTransactionId" IS NOT NULL;
CREATE INDEX IF NOT EXISTS "IX_financial_transactions_AdvancePlanId" ON financial_transactions ("AdvancePlanId") WHERE "AdvancePlanId" IS NOT NULL;

CREATE TABLE IF NOT EXISTS payroll_periods (
    "Id" uuid PRIMARY KEY,
    "CompanyId" uuid NOT NULL REFERENCES companies("Id") ON DELETE RESTRICT,
    "StartsOn" date NOT NULL,
    "EndsOn" date NOT NULL,
    "PayCycle" integer NOT NULL DEFAULT 0,
    "Status" integer NOT NULL DEFAULT 1,
    "CreatedByUserId" uuid NOT NULL,
    "ApprovedByManagerUserId" uuid,
    "ApprovedAtUtc" timestamptz,
    "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT "ck_payroll_period_date_range" CHECK ("EndsOn" >= "StartsOn"),
    CONSTRAINT "ck_payroll_period_pay_cycle" CHECK ("PayCycle" BETWEEN 0 AND 3)
);
CREATE UNIQUE INDEX IF NOT EXISTS "IX_payroll_periods_ActiveCompanyCycleDates" ON payroll_periods ("CompanyId", "PayCycle", "StartsOn", "EndsOn") WHERE "Status" <> 7;

CREATE TABLE IF NOT EXISTS payroll_items (
    "Id" uuid PRIMARY KEY,
    "PayrollPeriodId" uuid NOT NULL REFERENCES payroll_periods("Id") ON DELETE RESTRICT,
    "EmployeeId" uuid NOT NULL REFERENCES employees("Id") ON DELETE RESTRICT,
    "GrossEarnings" numeric(12,2) NOT NULL DEFAULT 0,
    "TotalDeductions" numeric(12,2) NOT NULL DEFAULT 0,
    "NetPayable" numeric(12,2) NOT NULL DEFAULT 0,
    "PaidAmount" numeric(12,2) NOT NULL DEFAULT 0,
    "BalanceDue" numeric(12,2) NOT NULL DEFAULT 0,
    "PolicySnapshotJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
    CONSTRAINT "UQ_payroll_items_period_employee" UNIQUE ("PayrollPeriodId", "EmployeeId"),
    CONSTRAINT "ck_payroll_item_nonnegative_paid_amount" CHECK ("PaidAmount" >= 0)
);

CREATE TABLE IF NOT EXISTS payroll_line_items (
    "Id" uuid PRIMARY KEY,
    "PayrollItemId" uuid NOT NULL REFERENCES payroll_items("Id") ON DELETE RESTRICT,
    "Type" integer NOT NULL,
    "Direction" integer NOT NULL,
    "Amount" numeric(12,2) NOT NULL CHECK ("Amount" >= 0),
    "Description" varchar(500) NOT NULL DEFAULT '',
    "SourceReference" varchar(120)
);

CREATE TABLE IF NOT EXISTS employee_payments (
    "Id" uuid PRIMARY KEY,
    "EmployeeId" uuid NOT NULL REFERENCES employees("Id") ON DELETE RESTRICT,
    "RecordedByUserId" uuid NOT NULL,
    "Amount" numeric(12,2) NOT NULL CHECK ("Amount" > 0),
    "PaidAtUtc" timestamptz NOT NULL,
    "PaymentMethod" varchar(40) NOT NULL DEFAULT 'Cash',
    "ReferenceNumber" varchar(100),
    "IdempotencyKey" varchar(100)
);
CREATE INDEX IF NOT EXISTS "IX_employee_payments_EmployeeId_PaidAtUtc" ON employee_payments ("EmployeeId", "PaidAtUtc");
CREATE UNIQUE INDEX IF NOT EXISTS "IX_employee_payments_IdempotencyKey" ON employee_payments ("IdempotencyKey") WHERE "IdempotencyKey" IS NOT NULL;

CREATE TABLE IF NOT EXISTS payment_allocations (
    "Id" uuid PRIMARY KEY,
    "EmployeePaymentId" uuid NOT NULL REFERENCES employee_payments("Id") ON DELETE RESTRICT,
    "PayrollItemId" uuid NOT NULL REFERENCES payroll_items("Id") ON DELETE RESTRICT,
    "Amount" numeric(12,2) NOT NULL CHECK ("Amount" > 0)
);

CREATE TABLE IF NOT EXISTS audit_logs (
    "Id" uuid PRIMARY KEY,
    "ActorUserId" uuid,
    "EntityName" varchar(120) NOT NULL,
    "EntityId" varchar(120),
    "Action" varchar(80) NOT NULL,
    "Reason" varchar(1000),
    "BeforeJson" text,
    "AfterJson" text,
    "OccurredAtUtc" timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX IF NOT EXISTS "IX_audit_logs_EntityName_EntityId_OccurredAtUtc" ON audit_logs ("EntityName", "EntityId", "OccurredAtUtc");
CREATE INDEX IF NOT EXISTS "IX_audit_logs_ActorUserId" ON audit_logs ("ActorUserId");


-- ASP.NET Core Identity tables. The application never exposes public registration.
CREATE TABLE IF NOT EXISTS "AspNetRoles" (
    "Id" uuid PRIMARY KEY,
    "Name" varchar(256),
    "NormalizedName" varchar(256),
    "ConcurrencyStamp" text
);
CREATE UNIQUE INDEX IF NOT EXISTS "RoleNameIndex" ON "AspNetRoles" ("NormalizedName") WHERE "NormalizedName" IS NOT NULL;

CREATE TABLE IF NOT EXISTS "AspNetUsers" (
    "Id" uuid PRIMARY KEY,
    "CompanyId" uuid NOT NULL REFERENCES companies("Id") ON DELETE RESTRICT,
    "EmployeeId" uuid REFERENCES employees("Id") ON DELETE RESTRICT,
    "IsActive" boolean NOT NULL DEFAULT true,
    "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
    "UserName" varchar(256),
    "NormalizedUserName" varchar(256),
    "Email" varchar(256),
    "NormalizedEmail" varchar(256),
    "EmailConfirmed" boolean NOT NULL DEFAULT false,
    "PasswordHash" text,
    "SecurityStamp" text,
    "ConcurrencyStamp" text,
    "PhoneNumber" text,
    "PhoneNumberConfirmed" boolean NOT NULL DEFAULT false,
    "TwoFactorEnabled" boolean NOT NULL DEFAULT false,
    "LockoutEnd" timestamptz,
    "LockoutEnabled" boolean NOT NULL DEFAULT true,
    "AccessFailedCount" integer NOT NULL DEFAULT 0
);
CREATE UNIQUE INDEX IF NOT EXISTS "UserNameIndex" ON "AspNetUsers" ("NormalizedUserName") WHERE "NormalizedUserName" IS NOT NULL;
CREATE INDEX IF NOT EXISTS "EmailIndex" ON "AspNetUsers" ("NormalizedEmail");
CREATE UNIQUE INDEX IF NOT EXISTS "IX_AspNetUsers_EmployeeId" ON "AspNetUsers" ("EmployeeId") WHERE "EmployeeId" IS NOT NULL;

CREATE TABLE IF NOT EXISTS "AspNetRoleClaims" (
    "Id" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    "RoleId" uuid NOT NULL REFERENCES "AspNetRoles"("Id") ON DELETE CASCADE,
    "ClaimType" text,
    "ClaimValue" text
);
CREATE INDEX IF NOT EXISTS "IX_AspNetRoleClaims_RoleId" ON "AspNetRoleClaims" ("RoleId");

CREATE TABLE IF NOT EXISTS "AspNetUserClaims" (
    "Id" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    "UserId" uuid NOT NULL REFERENCES "AspNetUsers"("Id") ON DELETE CASCADE,
    "ClaimType" text,
    "ClaimValue" text
);
CREATE INDEX IF NOT EXISTS "IX_AspNetUserClaims_UserId" ON "AspNetUserClaims" ("UserId");

CREATE TABLE IF NOT EXISTS "AspNetUserLogins" (
    "LoginProvider" varchar(128) NOT NULL,
    "ProviderKey" varchar(128) NOT NULL,
    "ProviderDisplayName" text,
    "UserId" uuid NOT NULL REFERENCES "AspNetUsers"("Id") ON DELETE CASCADE,
    PRIMARY KEY ("LoginProvider", "ProviderKey")
);
CREATE INDEX IF NOT EXISTS "IX_AspNetUserLogins_UserId" ON "AspNetUserLogins" ("UserId");

CREATE TABLE IF NOT EXISTS "AspNetUserRoles" (
    "UserId" uuid NOT NULL REFERENCES "AspNetUsers"("Id") ON DELETE CASCADE,
    "RoleId" uuid NOT NULL REFERENCES "AspNetRoles"("Id") ON DELETE CASCADE,
    PRIMARY KEY ("UserId", "RoleId")
);
CREATE INDEX IF NOT EXISTS "IX_AspNetUserRoles_RoleId" ON "AspNetUserRoles" ("RoleId");

CREATE TABLE IF NOT EXISTS "AspNetUserTokens" (
    "UserId" uuid NOT NULL REFERENCES "AspNetUsers"("Id") ON DELETE CASCADE,
    "LoginProvider" varchar(128) NOT NULL,
    "Name" varchar(128) NOT NULL,
    "Value" text,
    PRIMARY KEY ("UserId", "LoginProvider", "Name")
);

CREATE TABLE IF NOT EXISTS leave_requests (
    "Id" uuid PRIMARY KEY,
    "EmployeeId" uuid NOT NULL REFERENCES employees("Id") ON DELETE RESTRICT,
    "LeaveTypeId" uuid NOT NULL REFERENCES leave_types("Id") ON DELETE RESTRICT,
    "StartsOn" date NOT NULL,
    "EndsOn" date NOT NULL,
    "Status" integer NOT NULL DEFAULT 1,
    "Reason" varchar(1000) NOT NULL,
    "RequestedByUserId" uuid NOT NULL REFERENCES "AspNetUsers"("Id") ON DELETE RESTRICT,
    "ReviewedByUserId" uuid REFERENCES "AspNetUsers"("Id") ON DELETE RESTRICT,
    "ReviewedAtUtc" timestamptz,
    "ReviewNotes" varchar(1000),
    "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT "ck_leave_request_date_range" CHECK ("EndsOn" >= "StartsOn")
);
CREATE INDEX IF NOT EXISTS "IX_leave_requests_EmployeeId_Dates" ON leave_requests ("EmployeeId", "StartsOn", "EndsOn");

CREATE TABLE IF NOT EXISTS overtime_records (
    "Id" uuid PRIMARY KEY,
    "AttendanceSessionId" uuid NOT NULL REFERENCES attendance_sessions("Id") ON DELETE RESTRICT,
    "RequestedHours" numeric(7,2) NOT NULL CHECK ("RequestedHours" > 0),
    "ApprovedHours" numeric(7,2) CHECK ("ApprovedHours" IS NULL OR "ApprovedHours" > 0),
    "CalculationMode" integer NOT NULL,
    "AppliedRate" numeric(12,4),
    "AppliedMultiplier" numeric(6,3),
    "ApprovedAmount" numeric(12,2),
    "Status" integer NOT NULL DEFAULT 1,
    "Reason" varchar(1000) NOT NULL DEFAULT '',
    "RequestedByUserId" uuid NOT NULL REFERENCES "AspNetUsers"("Id") ON DELETE RESTRICT,
    "ReviewedByUserId" uuid REFERENCES "AspNetUsers"("Id") ON DELETE RESTRICT,
    "RequestedAtUtc" timestamptz NOT NULL DEFAULT now(),
    "ReviewedAtUtc" timestamptz
);
CREATE INDEX IF NOT EXISTS "IX_overtime_records_SessionId_RequestedAtUtc" ON overtime_records ("AttendanceSessionId", "RequestedAtUtc");
CREATE UNIQUE INDEX IF NOT EXISTS "IX_overtime_records_OneActivePerSession" ON overtime_records ("AttendanceSessionId") WHERE "Status" IN (1, 2);
