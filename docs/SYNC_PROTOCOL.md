# Sync Protocol (Baseline V1.0)

## Identifiers and ordering

- UUIDv7 identifiers; a client mints the id offline, so no id is rewritten later.
- `change_seq` is a monotonic server counter. Pull pages are ordered by `change_seq` and
  limited to 500 changes.
- Every accepted change bumps `sync_entity_revision (entity_type, entity_id)`. Business-table
  revisions are also bumped when the row exists.

## Client loop (Android `SyncRepository`, Windows `CompanyGuardApiClient`)

1. Pull: `GET /api/v1/sync/pull?since=<watermark>&deviceId=<id>`.
2. Apply changes and tombstones; store the new watermark only after the page is applied, so an
   interrupted run resumes without a gap.
3. Do not apply a pulled change for an entity that still has a pending outbox row.
4. Push: `POST /api/v1/sync/push?deviceId=<id>` with up to 100 operations.
5. Before sending, check each row against `OutboxPolicy` (types `reminder`, `task`, `contract`,
   `document`, `asset`; operations `create`, `update`, `delete`). An unsupported row goes to
   `sync_conflict` with a French `reason` and is removed from the outbox; it is never skipped.
6. For each result: accepted → update local revision and delete the outbox row; conflict →
   record `sync_conflict`, apply the server state locally, delete the outbox row; error →
   retry with backoff, bounded attempts (then dead-letter with the server error).
7. Repeat until nothing is pending. No polling: WorkManager runs the sync every 15 minutes,
   after login, and when the device regains network.

## Windows durable outbox

- The desktop app keeps pending local changes in a JSON file written with an atomic replace:
  `%LOCALAPPDATA%\COMPANY GUARD\sync-outbox.json`.
- Each entry has a UUIDv7 entity id and an idempotency key created once. The key never changes
  across retries or restarts, so the server applies the change once.
- The drain runs at startup and every 2 minutes. It sends oldest first, 100 per batch, and
  removes an entry only after `Accepted = true`.
- Network failure, timeout and 5xx keep every entry and show a French status text. Conflicts and
  permanent refusals move to a dead-letter list with the payload kept.
- Queued automatically when the service is unreachable: reminder create/update/delete,
  reminder complete and snooze, and create/update/delete for task, contract, document metadata
  and asset. Each entry records the DTO `Revision` it was based on; a stale revision becomes a
  conflict.
- Task complete is an `update` with `status = "done"` (the server stamps the completion date).
  Document trash/restore is an `update` with `trashed = true/false`. Contract renew is an
  `update` with end date + 1 year and status `active`, matching `POST /contracts/{id}/renew`.
  Permanent delete from the trash is a `delete`.
- Binary upload is not part of the JSON push. A failed upload is stored as a pending file
  (`PendingUploadStore`) and replayed through `POST /documents/{id}/versions` after the next
  successful sync. The SHA-256 of the pending file is compared with the server versions first,
  so a retry after an unclear outcome does not create a duplicate version.
- Still online-only: document binary download/open and the global trash purge.

## Operations

- `create`, `update`, `delete` for `reminder`, `task`, `contract`, `document`, `asset`.
- `idempotency_key` is required and unique per entity. Replaying the same key returns the
  original `change_seq`.
- `base_revision` is the revision the client last saw. If it differs from the server revision,
  the operation is refused with `conflictPayloadJson` and `error = "Conflit de révision."`.

## Security

- Every pull is filtered by the caller's read permission for each entity type.
- Every push checks the write permission for the operation.
- A revoked device is refused with 403; a revoked access token gets 401.
- Server payloads are stored, not executed. Entity types outside the list are rejected.

## Windows upload replay

- `PendingUploadStore` copies the bytes to `%LOCALAPPDATA%\COMPANY GUARD\pending-uploads` and
  writes one atomic JSON manifest per item. The drain runs after the outbox sync at startup and
  every 2 minutes.
- An item is removed only after the server accepted the version or its SHA-256 was already
  present in the document versions. A failure keeps the item for the next drain.
- The push client, the upload client and the drain are in `CompanyGuard.OfflineSync`, so the
  desktop app and the integration tests run the same code. `OfflineDrainIntegrationTests` prove
  upload completion, no duplicate on a second drain, and queued task/trash replay after the
  server was unreachable.

## Limits

- No field-level merge in V1.0: the server state wins locally and the local payload is kept in
  `sync_conflict` for the user.
- Binary document content is not part of sync; only metadata changes are exchanged.
- Advanced synchronisation (field merge, presence, live updates) stays deferred to V1.1 by D7.
