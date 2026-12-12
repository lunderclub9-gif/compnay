# Sync Protocol (Baseline V1.0)

- UUIDv7 identifiers. change_seq monotonic server-side counter.
- Pull before push. GET /api/v1/sync/pull?since returns change_log rows.
- Push accepts up to N operations with idempotency keys; returns accepted/conflict.
- Tombstones win. No field-level merge (Release 1.1).
- Retry with exponential backoff on client. No permanent polling.
