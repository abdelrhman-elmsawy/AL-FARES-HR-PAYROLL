-- Additive, non-destructive guards for active attendance breaks and overtime requests.
-- The preflight checks stop safely if legacy duplicate active rows already exist.
BEGIN;

DO $$
BEGIN
    IF EXISTS (
        SELECT 1
        FROM break_records
        WHERE "Status" = 1
        GROUP BY "AttendanceSessionId"
        HAVING COUNT(*) > 1
    ) THEN
        RAISE EXCEPTION 'Cannot add open-break uniqueness: duplicate open breaks already exist.';
    END IF;

    IF EXISTS (
        SELECT 1
        FROM overtime_records
        WHERE "Status" IN (1, 2)
        GROUP BY "AttendanceSessionId"
        HAVING COUNT(*) > 1
    ) THEN
        RAISE EXCEPTION 'Cannot add active-overtime uniqueness: duplicate pending/approved requests already exist.';
    END IF;
END $$;

CREATE UNIQUE INDEX IF NOT EXISTS "IX_break_records_OneOpenPerSession"
    ON break_records ("AttendanceSessionId")
    WHERE "Status" = 1;

CREATE UNIQUE INDEX IF NOT EXISTS "IX_overtime_records_OneActivePerSession"
    ON overtime_records ("AttendanceSessionId")
    WHERE "Status" IN (1, 2);

COMMIT;
