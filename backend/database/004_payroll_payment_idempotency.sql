-- Add an optional idempotency key to payroll payments.
-- Existing payments remain unchanged; new clients may provide a stable retry key.
BEGIN;

ALTER TABLE employee_payments
    ADD COLUMN IF NOT EXISTS "IdempotencyKey" varchar(100);

CREATE UNIQUE INDEX IF NOT EXISTS "IX_employee_payments_IdempotencyKey"
    ON employee_payments ("IdempotencyKey")
    WHERE "IdempotencyKey" IS NOT NULL;

COMMIT;
