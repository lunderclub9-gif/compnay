ALTER TABLE change_log ADD COLUMN idempotency_key TEXT;
CREATE UNIQUE INDEX IF NOT EXISTS ux_change_log_idempotency_key ON change_log(idempotency_key) WHERE idempotency_key IS NOT NULL;
