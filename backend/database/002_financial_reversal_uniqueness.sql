-- Additive, non-destructive guard for one reversal per original financial transaction.
-- Review existing duplicate ReversesTransactionId values before applying to an existing database.
BEGIN;

CREATE UNIQUE INDEX IF NOT EXISTS "IX_financial_transactions_ReversesTransactionId"
    ON financial_transactions ("ReversesTransactionId")
    WHERE "ReversesTransactionId" IS NOT NULL;

COMMIT;
