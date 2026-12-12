# COMPANY GUARD — Requirements Traceability

Date: 12 December 2026  
Branch: `feature/company-guard-v1-complete`  
Verified commit: `74e96a9` plus local completion changes  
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
| Offline local data | IMPLEMENTED (partial) | Room `ReminderEntity` only. |
| Android Keystore | IMPLEMENTED | `EncryptedSharedPreferences`. |
| Background synchronization | IMPLEMENTED (partial) | `SyncWorker`. |
| Outbox for offline changes | NOT RUN | Not implemented. |
| Device management and logout | IMPLEMENTED (partial) | Logout in `AuthRepository`. |

## 7. Synchronization

| Requirement | State | Evidence |
| --- | --- | --- |
| Initial and incremental sync | IMPLEMENTED | Sync endpoints. |
| Change sequence pagination | IMPLEMENTED | Limit 500. |
| Offline outbox | NOT RUN | Not implemented. |
| Idempotent operations | IMPLEMENTED | Idempotency keys. |
| Tombstones | IMPLEMENTED | Tombstones migration. |
| Retry and exponential backoff | NOT RUN | Client retry not implemented. |
| Conflict detection and 409 handling | IMPLEMENTED | Revision conflict detection. |
| Permission-change handling | IMPLEMENTED | Auth checks. |
| Pull-before-push | NOT RUN | Not implemented. |
| Device revocation | IMPLEMENTED | Device revoke endpoint. |
| Safe recovery after interrupted sync | NOT RUN | Not implemented. |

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