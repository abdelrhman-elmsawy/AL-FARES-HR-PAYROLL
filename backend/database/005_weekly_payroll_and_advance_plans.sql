-- Additive, non-destructive upgrade for weekly payroll, employee pay cycles,
-- cancellable/coexisting payroll periods, and advance installment plans.
-- Preserves all existing employee, attendance, financial, and payroll records.
BEGIN;

-- 1. Weekly wage fields and employee pay cycle on employee_salary_rules.
-- PayCycle values: 1 = Monthly (default for existing rows), 2 = Weekly, 3 = BiWeekly.
ALTER TABLE employee_salary_rules
    ADD COLUMN IF NOT EXISTS "WeeklySalary" numeric(12,2),
    ADD COLUMN IF NOT EXISTS "WeeklyDayDivisor" numeric(5,2),
    ADD COLUMN IF NOT EXISTS "PayCycle" integer NOT NULL DEFAULT 1;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conname = 'ck_salary_rule_pay_cycle'
          AND conrelid = 'public.employee_salary_rules'::regclass
    ) THEN
        ALTER TABLE employee_salary_rules
            ADD CONSTRAINT "ck_salary_rule_pay_cycle"
            CHECK ("PayCycle" IN (1, 2, 3));
    END IF;
END $$;

-- 2. PayCycle on payroll_periods and partial unique index so cancelled periods can be
-- recreated and weekly/monthly cycles can coexist without date-range collisions.
-- PayCycle values: 0 = All (default for existing rows), 1 = Monthly, 2 = Weekly, 3 = BiWeekly.
ALTER TABLE payroll_periods
    ADD COLUMN IF NOT EXISTS "PayCycle" integer NOT NULL DEFAULT 0;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conname = 'ck_payroll_period_pay_cycle'
          AND conrelid = 'public.payroll_periods'::regclass
    ) THEN
        ALTER TABLE payroll_periods
            ADD CONSTRAINT "ck_payroll_period_pay_cycle"
            CHECK ("PayCycle" BETWEEN 0 AND 3);
    END IF;
END $$;

ALTER TABLE payroll_periods
    DROP CONSTRAINT IF EXISTS "UQ_payroll_period_company_dates";

DROP INDEX IF EXISTS "IX_payroll_periods_CompanyId_StartsOn_EndsOn";

CREATE UNIQUE INDEX IF NOT EXISTS "IX_payroll_periods_ActiveCompanyCycleDates"
    ON payroll_periods ("CompanyId", "PayCycle", "StartsOn", "EndsOn")
    WHERE "Status" <> 7;

-- 3. Advance installment plans table.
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

CREATE INDEX IF NOT EXISTS "IX_advance_plans_CompanyId_EmployeeId"
    ON advance_plans ("CompanyId", "EmployeeId");

CREATE UNIQUE INDEX IF NOT EXISTS "IX_advance_plans_IdempotencyKey"
    ON advance_plans ("IdempotencyKey")
    WHERE "IdempotencyKey" IS NOT NULL;

-- 4. Optional installment link on financial_transactions.
ALTER TABLE financial_transactions
    ADD COLUMN IF NOT EXISTS "AdvancePlanId" uuid REFERENCES advance_plans("Id") ON DELETE RESTRICT,
    ADD COLUMN IF NOT EXISTS "InstallmentNumber" integer;

CREATE INDEX IF NOT EXISTS "IX_financial_transactions_AdvancePlanId"
    ON financial_transactions ("AdvancePlanId")
    WHERE "AdvancePlanId" IS NOT NULL;

COMMIT;
