# M5 — Android, Baseline Sync, Backup and Release

Branch: feature/company-guard-m5
Status: Partial. Android application cannot be built (no JDK/Gradle/Android SDK in environment). Backend sync and backup endpoints implemented.

## Implemented (backend)
- Sync endpoints: GET /api/v1/sync/pull, POST /api/v1/sync/push over change_log feed.
- Backup endpoints: POST /api/v1/backup/run (zip of DB + blobs + SHA-256), GET /api/v1/backup/list.
- Sync contracts.

## Not implemented / blocked
- Android application (Kotlin/Compose/Room/Keystore) — blocked: no JDK/Gradle/Android SDK.
- Restore workflow and restore on different PC — not implemented (manual procedure documented).
- WiX installer finalization, staged updates, rollback — not implemented.
- Release APK — not built.

## D7
Advanced synchronisation deferred to Release 1.1 (refused). Baseline sync implemented as above.
