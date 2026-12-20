-- Additive, non-destructive guard for one reversal per original financial transaction.
-- Review existing duplicate ReversesTransactionId values before applying to an existing database.
BEGIN;

DO $reversal_check$
BEGIN
    IF EXISTS (
        SELECT 1
        FROM financial_transactions
        WHERE "ReversesTransactionId" IS NOT NULL
        GROUP BY "ReversesTransactionId"
        HAVING COUNT(*) > 1
    ) THEN
        RAISE EXCEPTION 'Cannot add reversal uniqueness: duplicate reversal records already exist.';
    END IF;
END $reversal_check$;

CREATE UNIQUE INDEX IF NOT EXISTS "IX_financial_transactions_ReversesTransactionId"
    ON financial_transactions ("ReversesTransactionId")
    WHERE "ReversesTransactionId" IS NOT NULL;

COMMIT;
