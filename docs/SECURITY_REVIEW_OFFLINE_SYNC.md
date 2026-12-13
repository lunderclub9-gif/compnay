# Security review and offline sync hardening

Date: 12 December 2026  
Branch: `feature/company-guard-offline-sync-hardening`  
Base commit: `8a73cfe11bcc58b47459e8898f45d19b7a6b558a` (`feature/company-guard-v1-complete`)

This document records what was verified in the code, what was fixed, and what remains
unverified. No Windows 11 host, Android phone or 4 GB test machine was available, so device
acceptance and performance results are not claimed.

## 1. Findings verified before the fixes

| # | Finding | Where | Severity | State |
| --- | --- | --- | --- | --- |
| 1 | Login wrote the refresh token to storage but did not update the in-memory `_refreshToken` state, so the first refresh after login failed. | `AuthRepository.kt` (previous version) | High | FIXED |
| 2 | Logout used `GlobalScope`, which is unstructured and survives the repository lifetime. | `AuthRepository.kt` | Medium | FIXED |
| 3 | The API base URL was hardcoded to `https://10.0.2.2:7443/`, an emulator-only address. Real phones could not connect. | `ServiceLocator.kt` | Critical | FIXED |
| 4 | `SyncWorker` only refreshed the reminder list. It ignored the outbox, fetch failures, authentication and retry policy. | `SyncWorker.kt` | Critical | FIXED |
| 5 | Device revocation updated the `device` row but never wrote a `device_revocation` row, so `IsDeviceRevoked` always returned false. | `IdentityStore.RevokeDevice`, `SyncEndpoints` | Critical | FIXED |
| 6 | Sync push accepted every entity type without checking the caller's permissions. | `SyncEndpoints.cs` | Critical | FIXED |
| 7 | Sync pull returned every entity type to every authenticated user, regardless of role. | `SyncEndpoints.cs` | High | FIXED |
| 8 | Conflict detection read `revision` from business tables that are not populated by sync, so a create followed by an update never conflicted. | `SyncEndpoints.GetRevision` | High | FIXED |
| 9 | The push replay check matched only the idempotency key, so a key reused for a different entity could be reported as accepted. | `SyncEndpoints.cs` | Medium | FIXED |
| 10 | No offline outbox and no pull-before-push existed on Android. | Android data layer | Critical | FIXED |
| 11 | Every reminder update returned HTTP 500 because `ReminderStore.Update` bound the `$id` parameter twice. | `ReminderStore.Update` | Critical | FIXED |
| 12 | A direct reminder write did not update `sync_entity_revision`, so an offline client had no revision to send as its base. | `ReminderEndpoints` | High | FIXED |

## 2. Fixes applied

### 2.1 Android authentication

- Login persists and mirrors both access and refresh tokens, plus device id and user name.
- Refresh rotates the pair under a `Mutex`; the rotated refresh token is written to
  Keystore-backed `EncryptedSharedPreferences` before it is used again.
- A 401 or 403 on refresh clears the session and sets `sessionExpired`, so the UI returns to
  the login screen instead of staying in a false authenticated state.
- Network failures keep the session: an offline phone is not logged out.
- Logout clears local state first (works offline) and sends remote revocation from a
  `SupervisorJob` scope, not `GlobalScope`.
- No password or token is logged anywhere.

### 2.2 Android server connection

- `ServerEndpoint` accepts only `https://`, rejects credentials, query strings and invalid
  ports, accepts LAN IPv4/IPv6 addresses and hostnames, and normalises a trailing slash.
- `SecureSettingsStore` keeps the endpoint and optional certificate pin in
  `EncryptedSharedPreferences`.
- `ApiClientFactory` keeps platform TLS validation and hostname verification. A pin is only
  added as an additional constraint when the owner provides the server fingerprint.
  Cleartext traffic is disabled in the manifest.
- The login screen has server address, certificate fingerprint, "Tester la connexion" and
  French diagnostics for unreachable host, timeout, TLS/pin failure and unhealthy service.

### 2.3 Android sync engine

- Room schema v2 adds `outbox`, `sync_state` and `sync_conflict`; migration `1 → 2` keeps
  existing reminders. Schema v3 adds `sync_conflict.reason` via `MIGRATION_2_3`.
- `OutboxPolicy` lists the entity types and operations the engine can send
  (`reminder`, `task`, `contract`, `document`, `asset` × `create`, `update`, `delete`). A queued
  row outside that list is never skipped silently: it is written to `sync_conflict` with a
  French reason and removed from the outbox in the same run, so it surfaces to the user.
- After a run with conflicts or unsupported rows, the reminder screen shows
  "N modification(s) n'ont pas été synchronisées…" instead of a silent success.
- Writes are local-first: the reminder is stored, then an outbox row with a UUIDv7 entity id,
  a UUIDv7 idempotency key and the base revision.
- `SyncRepository.sync()` pulls pages of 500, applies tombstones, advances the watermark after
  each page, then pushes up to 100 outbox operations.
- A pulled change never overwrites an entity that still has a pending outbox row.
- An accepted push updates the local revision and removes the outbox row.
- A stale base revision records a conflict, keeps the local payload in `sync_conflict`, and
  applies the server state locally (no field-level merge in V1.0).
- A rejected permission or invalid operation is retried a bounded number of times, then
  recorded as a conflict so the user can see the local change.
- `SyncWorker` requires network, retries transient failures with exponential backoff, and
  returns success only when the run actually completed or there is nothing to do.

### 2.4 Server

- Migration `0007_sync_entity_revision` adds a per-entity revision counter, independent of the
  business tables, so offline-created entities have reliable conflict detection.
- Pull filters by the caller's read permissions and returns the entity revision.
- Push checks create/update/delete permission per entity type, requires an idempotency key,
  limits the batch to 200 operations, and rejects unknown entity types and operations.
- `SyncEntityApplier` materialises every accepted operation into the business tables through
  `ReminderStore` / `RecordStore` with the same validation and revision bump as the online
  endpoints, for reminder, task, contract, document and asset. Delete removes the row and
  writes a tombstone; the per-entity sync revision advances on every accepted change.
- Revocation writes `device_revocation`; sync checks both that table and the device row.
- Watermarks and device last-seen are updated on pull and push.

### 2.5 Windows client

- `CompanyGuardApiClient` gained `PullSyncAsync` and `PushSyncAsync` with the same protocol,
  a device id from login, and one refresh-and-retry on HTTP 401.
- A durable Windows outbox now exists in `CompanyGuard.OfflineSync`:
  - `SyncOutbox` stores pending operations in `%LOCALAPPDATA%\COMPANY GUARD\sync-outbox.json`.
    Every save writes a temporary file and then replaces the file atomically, so a crash or a
    power loss leaves a complete file, never a partial one. The file is read on startup, so an
    entry survives a process restart.
  - Each entry has a fixed entity id (UUIDv7) and a fixed idempotency key created at enqueue
    time. The server replay check uses the key, so resending after an unclear outcome applies
    the change once.
  - `OfflineSyncService` sends entries oldest first, 100 per batch. It removes an entry only
    when the server returns `Accepted = true`. Network failure, timeout and 5xx keep the queue
    and return a non-fatal status message. A conflict or a permanent refusal moves the entry to
    a dead-letter list after a bounded number of attempts, with its payload kept.
  - The main window drains the queue at startup and every 2 minutes. The result is shown in the
    sidebar as French status text; it never opens a dialog and never stops the app.
  - Wired local writes: when the service is unreachable, these are stored in the outbox with a
    message that they will sync automatically, each with the server revision it was based on:
    reminder create/update/delete, reminder complete and snooze, and create/update/delete for
    task, contract, document (metadata) and asset. Update and delete carry `Revision` from the
    DTO, so a stale edit becomes a conflict instead of an overwrite.
  - Direct writes to reminders and to the four record types now bump `sync_entity_revision`, and
    their DTOs expose that revision, so the revision an offline client stores matches the
    server's conflict check.
- The service writes pushed operations into the business tables through `SyncEntityApplier`,
  so a replayed offline write appears in the Windows and Android lists. Before this change, a
  pushed reminder existed only in `change_log`.
- Additional writes queued through the same outbox, without a new protocol operation:
  - Task complete → `task/update` with `status = "done"`; the applier stamps the completion date
    and user, like the online complete endpoint.
  - Document trash and restore → `document/update` with an explicit `trashed` flag; both are
    idempotent, so a replay keeps the first trash time and a restore clears it.
  - Permanent delete from the trash → `document/delete`.
  - Contract renew → `contract/update` with end date + 1 year and status `active`, the same rule
    as the new `POST /contracts/{id}/renew` endpoint (that endpoint was missing and is now
    implemented; the desktop Renew command failed before).
- Document binary upload cannot travel through the JSON push channel. On failure the file bytes
  are copied to `%LOCALAPPDATA%\COMPANY GUARD\pending-uploads` by `PendingUploadStore` (atomic
  manifest, SHA-256). The desktop drain sends each pending version after the next successful
  sync and removes it only after the server accepted it. A version whose SHA-256 is already on
  the server is treated as uploaded, so an unclear outcome does not create a duplicate version.
- The push transport (`HttpSyncPushClient`), the upload transport (`HttpPendingUploadClient`) and
  the drain (`PendingUploadDrainer`) live in `CompanyGuard.OfflineSync` and are used by the
  desktop app, so the integration tests exercise the shipped code, not a copy.
- Still online-only, with an explicit French message instead of a silent failure:
  document binary download/open (a read; the bytes exist only on the server) and the global
  trash purge (server housekeeping across all trashed documents). Backup and restore screens
  also need the service.

### 2.4 Android local data encryption at rest

- The Room database (`reminders`, `outbox`, `sync_conflict`, `sync_state`) is now a SQLCipher
  file (`AppDatabaseFactory`). The whole file is encrypted, so the outbox JSON is encrypted too.
- The SQLCipher passphrase is 32 random bytes, written as 64 hexadecimal characters, and kept
  only in Keystore-backed `EncryptedSharedPreferences` (`DatabaseKeyStore`). Without the Android
  Keystore key of the device the file cannot be read.
- A database written by an older, unencrypted version is converted once by `sqlcipher_export`
  before Room opens it. The plaintext file and its journals are removed after the export.
- If the stored key no longer matches the file, the file is renamed to
  `companyguard.db.unreadable-<time>` instead of being deleted, and a new encrypted database is
  created.
- Local files use AES-256-GCM (`AesGcmBox`) with a non-exportable Android Keystore key
  (`KeystoreKeyProvider`). `EncryptedFileStore` writes each pending upload as ciphertext with an
  atomic rename. The Android app has no document upload screen yet, so no pending-upload file is
  written by the current UI; the store is ready for it.
- The JVM tests prove the format: a sealed payload does not contain the business text, a wrong
  key fails, a modified or truncated file fails, and the database header check separates plain
  SQLite from encrypted data. The on-device test (`DatabaseEncryptionTest`) checks the real
  database file and the wrong-key case; it needs a phone or an emulator.

## 3. Evidence

| Check | Result | Command |
| --- | --- | --- |
| .NET build | 0 warnings, 0 errors | `dotnet build CompanyGuard.CrossPlatform.slnx` |
| Desktop build | 0 warnings, 0 errors | `dotnet build src/CompanyGuard.Desktop/CompanyGuard.Desktop.csproj -p:EnableWindowsTargeting=true` |
| .NET tests | 124 passed, 0 failed, 6 skipped (Windows-only) | `dotnet test CompanyGuard.CrossPlatform.slnx` |
| Sync tests | 16 passed | `SyncEndpointTests` (stale revision, revocation, unsupported type, idempotency, pull, invalid payload, direct write revision, reminder create/complete/snooze, task complete with idempotent replay, document trash/restore/conflict, contract renew endpoint, and create/update/conflict/delete round-trips for task, contract, document and asset) |
| Drain integration tests | 3 passed | `OfflineDrainIntegrationTests`: pending upload drains over HTTP and removes the pending file; a second drain finds the SHA-256 on the server and creates no duplicate; queued task create+complete survives an unreachable server and replays on reconnect; queued document trash replays with its base revision. |
| Windows outbox tests | 12 passed | `OfflineSyncServiceTests` (7) and `PendingUploadStoreTests` (5: copy+hash, ordering, removal, damaged manifest, missing file) |
| Android unit tests | 21 passed | `./gradlew :app:testDebugUnitTest` (`ServerEndpoint` 9, `OutboxPolicy` 4, `AtRestEncryption` 8) |
| Android build | `assembleDebug` success, APK produced | `./gradlew assembleDebug` |
| Full Windows solution | `CompanyGuard.slnx` compiles with `EnableWindowsTargeting=true`; packaging the Notifier MSIX fails on Linux (no Windows SDK `PriGen`) | `dotnet build CompanyGuard.slnx -p:EnableWindowsTargeting=true` |

## 4. Not verified

1. Windows 11 acceptance run: no host available.
2. Real Android phone against the Windows service over LAN: no device available.
3. Certificate pinning against the service certificate: the fingerprint flow exists, but it was
   not exercised against the real private CA.
4. Encrypted local data: the Android database is now a SQLCipher file keyed from the Android
   Keystore, and pending-upload files use AES-256-GCM with a Keystore key. The on-device proof
   (`DatabaseEncryptionTest`) needs a phone or an emulator and was not run here.
5. Performance on a 4 GB / N100 machine: not measured.
6. Document binary download/open and the global trash purge still need the service; they show a French message. Document binary upload is queued as a local pending file, not through the JSON push channel.
7. The drain integration tests use the real HTTPS endpoints with the fixture certificate; a Windows WPF run and a real Android device were still not possible.
7. The desktop drain was compiled and unit tested but not run in a WPF window on Windows.
8. The Notifier MSIX package cannot be produced on Linux; the desktop app itself builds with `EnableWindowsTargeting=true`.
