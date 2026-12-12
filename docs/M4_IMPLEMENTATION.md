# M4 — Business Records and Document Management

Branch: feature/company-guard-m4
Status: Implemented (backend + tests). UI (WPF) and search indexing remain partial.

## Implemented
- Migration 0004_records.sql: contract, document, document_version, blob, task, asset, maintenance_record, tag, entity_tag, change_log, sync_log; reminder.notification_offsets column.
- Domain entities in RecordsEntities.cs.
- Contracts DTOs in RecordContracts.cs.
- RecordStore (SQLite) for contracts, documents, versions, tasks, assets, maintenance.
- BlobStore (AES-256-GCM chunked, HKDF per generation, durable nonce ledger).
- RecordEndpoints: CRUD + permissions + 200 MB limit + version upload/download.
- Search endpoint (basic LIKE).
- Test: RecordEndpointTests (contract/task/document round trip) PASS.

## Partially implemented in integration branch
- MIME allowlist and magic-byte validation for uploads.
- Trash list, trash action and 30-day purge endpoint.

## Not implemented
- WPF screens for records (desktop UI).
- PDF preview / Office open.
- Full audit events for record operations.
