# COMPANY GUARD — Requirements Traceability

Date: 13 December 2026  
Branch: `feature/company-guard-offline-sync-hardening`  
Status legend: IMPLEMENTED / AUTOMATED TESTED / MANUALLY TESTED / NOT RUN / BLOCKED

## 1. Product scope

| Requirement | State | Evidence |
| --- | --- | --- |
| Reminder, task and document management | AUTOMATED TESTED | Backend endpoints and stores; `RecordEndpointTests`, `Reminder` tests. |
| No ERP features | IMPLEMENTED | No accounting, invoicing, payroll, inventory, sales or e-commerce code. |

## 2. Security

| Requirement | State | Evidence |
| --- | --- | --- |
| Argon2id password hashing | AUTOMATED TESTED | `Argon2PasswordHasher.cs`. |
| Access and refresh token lifecycle | AUTOMATED TESTED (backend); PARTIAL (clients) | Backend rotation/reuse detection tested; desktop and Android clients now store and rotate refresh tokens. |
| Refresh rotation and reuse detection | AUTOMATED TESTED | `AuthEndpoints.cs`, `AuthEndpointTests`. |
| Pairing code entropy, expiry, attempt limits | AUTOMATED TESTED | `PairingCode.cs`, `PairingEndpoints.cs`. |
| Authorization and ownership checks | AUTOMATED TESTED | Ownership checks added to all record endpoints (`RecordEndpoints.cs`). |
| DPAPI and Android Keystore | PARTIAL (desktop AUTOMATED TESTED; Android IMPLEMENTED) | `DpapiKeyProtector.cs`; Android uses `EncryptedSharedPreferences`. |
| Encrypted document storage | AUTOMATED TESTED | `BlobStore.cs` AES-256-GCM; upload/download tests. |
| Audit logging | IMPLEMENTED | `audit_event` append-only table; restore writes audit row. |
| HTTPS certificate pinning | IMPLEMENTED | `SetupClient.cs` validates service certificate. |
| Rate limiting and account lockout | IMPLEMENTED | Need broader endpoint verification. |
| Safe handling of secrets and recovery data | IMPLEMENTED | Recovery kit base64 API; desktop SaveFileDialog. |

## 3. Windows application

| Requirement | State | Evidence |
| --- | --- | --- |
| First-run setup and owner account | IMPLEMENTED | `FirstRunWizard`. |
| Login, logout, session management | PARTIAL | Desktop API has `LoginAsync`; no dedicated login screen yet (NOT RUN GUI). |
| Dashboard | IMPLEMENTED | `DashboardView`, `DashboardViewModel`. |
| Reminders and notifications | IMPLEMENTED | `RemindersView`, backend. |
| Tasks and calendar | IMPLEMENTED | `TasksView`, backend. |
| Contracts | IMPLEMENTED | `ContractsView`, backend. |
| Documents and attachments | AUTOMATED TESTED (backend) / IMPLEMENTED (UI) | `DocumentsView`, upload/download streaming. |
| Vehicles and equipment | IMPLEMENTED | `AssetsView`. |
| Maintenance schedules | IMPLEMENTED | Assets maintenance commands. |
| Search and filters | IMPLEMENTED | `SearchView`. |
| Trash and recovery | AUTOMATED TESTED (backend) / IMPLEMENTED (UI) | `TrashView`, restore endpoint. |
| Settings and user/device management | IMPLEMENTED | `SettingsView`, device list/revoke. |
| Backup and restore interface | IMPLEMENTED | `BackupView`, backup endpoints. |

## 4. Document management

| Requirement | State | Evidence |
| --- | --- | --- |
| Secure upload and download | AUTOMATED TESTED | `RecordEndpointTests` round-trip; streaming client. |
| Encrypted file storage | AUTOMATED TESTED | `BlobStore`. |
| MIME and file-type validation | AUTOMATED TESTED | `DocumentValidation`, magic-byte check. |
| File size limits | IMPLEMENTED | 200 MB limit. |
| Metadata and search | IMPLEMENTED | Basic LIKE search. |
| Preview for supported formats, including PDF | NOT RUN | No preview code. |
| Attachments linked to records | IMPLEMENTED | Contract/document/task/asset models. |
| Trash and safe deletion | AUTOMATED TESTED | Trash/restore/purge endpoints + test. |
| Audit events | IMPLEMENTED | Restore writes `audit_event`. |

## 5. Backup and restore

| Requirement | State | Evidence |
| --- | --- | --- |
| Encrypted backups | IMPLEMENTED | AES-256-GCM via `EncryptFile`. |
| Database and document backup | AUTOMATED TESTED | `BackupEndpointTests`. |
| Two backup destinations | IMPLEMENTED | `BackupDirectory` / `SecondaryBackupDirectory`. |
| Automatic daily backups | NOT RUN | Scheduler code not verified. |
| 30 daily and 12 monthly retention | IMPLEMENTED | `PruneInternal`. |
| SHA-256 integrity manifests | IMPLEMENTED | SHA-256 stored + verify. |
| Restore workflow | IMPLEMENTED (staging) | Restore endpoint extracts to staging + integrity check. |
| Restore to another Windows computer | NOT RUN | Not tested. |
| Failure recovery and interrupted backup handling | PARTIAL | Temp cleanup; not fully tested. |

## 6. Android

| Requirement | State | Evidence |
| --- | --- | --- |
| Kotlin and Jetpack Compose | AUTOMATED TESTED (build) | `assembleDebug` success, APK exists. |
| Login and device pairing | IMPLEMENTED (partial) | `LoginScreen`, `AuthRepository` (secure storage). |
| Reminders and local notifications | IMPLEMENTED (partial) | `RemindersScreen`, `NotificationWorker` per-reminder. |
| Tasks and calendar | NOT RUN | Not implemented. |
| Document access and downloads | NOT RUN | Not implemented. |
| Offline local data | IMPLEMENTED | Room reminders, outbox, sync state, conflicts (schema v3, conflict reason); the database is SQLCipher-encrypted at rest and a plain database is converted on upgrade. |
| Android Keystore | IMPLEMENTED | `EncryptedSharedPreferences` for session, server settings and the database passphrase; AES-256-GCM Keystore key for local files. |
| Background synchronization | IMPLEMENTED | `SyncWorker` runs pull-then-push with network constraint and exponential backoff. |
| Outbox for offline changes | IMPLEMENTED | Room `outbox` table with UUIDv7 ids and idempotency keys; unsupported rows dead-letter with a visible reason. |
| Device management and logout | IMPLEMENTED | Local-first logout, remote revocation best effort, session-expiry redirect. |

## 7. Synchronization

| Requirement | State | Evidence |
| --- | --- | --- |
| Initial and incremental sync | IMPLEMENTED | Sync endpoints. |
| Change sequence pagination | IMPLEMENTED | Limit 500. |
| Offline outbox | IMPLEMENTED (Android); API methods only on Windows | Room `outbox`; `PullSyncAsync`/`PushSyncAsync` in `CompanyGuardApiClient`. |
| Idempotent operations | IMPLEMENTED | `idempotency_key` unique index and replay checks keyed by entity. |
| Tombstones | IMPLEMENTED | Tombstones migration and pull merge. |
| Retry and exponential backoff | IMPLEMENTED (Android) | `SyncWorker` returns `retry` and WorkManager backs off exponentially. |
| Conflict detection and 409 handling | AUTOMATED TESTED | `sync_entity_revision` per entity; stale base revision returns `ConflictPayloadJson`; `SyncEndpointTests` covers all five entity types. |
| Permission-change handling | IMPLEMENTED | Pull filters by read permission; push checks the write permission per operation. |
| Pull-before-push | IMPLEMENTED | `SyncRepository.sync()` pulls, then drains the outbox. |
| Device revocation | IMPLEMENTED | `device_revocation` row written on revoke; sync refuses the device. |
| Safe recovery after interrupted sync | IMPLEMENTED | Watermark stored after each applied page; idempotency keys make push replay safe. |
| Windows offline queue | IMPLEMENTED | Durable atomic JSON outbox, idempotent replay, ack-only removal, retries and dead letters. Reminder create/update/delete/complete/snooze, task/contract/document/asset create/update/delete, task complete, contract renew, document trash/restore and permanent delete are queued with base revisions and replay through `SyncEntityApplier`. Document uploads are kept as pending local files and replayed with SHA-256 dedupe. |
| Offline document upload | AUTOMATED TESTED | `PendingUploadStoreTests` cover the store; `OfflineDrainIntegrationTests` prove the real drain over HTTP: version lands, pending file is removed, a second drain creates no duplicate. |

## 8. Performance and acceptance

| Requirement | State | Evidence |
| --- | --- | --- |
| Windows 11 installation and uninstallation | NOT RUN | No hardware. |
| Service startup and restart | NOT RUN | No hardware. |
| Reboot and automatic startup | NOT RUN | No hardware. |
| Notification delivery and activation | NOT RUN | No hardware. |
| Desktop-to-service communication | IMPLEMENTED | `SetupClient`. |
| Android pairing and notifications | NOT RUN | No device. |
| Offline operation and sync recovery | NOT RUN | No device. |
| Backup and restore on another machine | NOT RUN | Not tested. |
| Installer update and rollback | NOT RUN | Not tested. |
| Memory and CPU budgets | NOT MEASURED | No measurement. |