# COMPANY GUARD — Requirements Traceability

Status legend: IMPLEMENTED / PARTIAL / MISSING / BLOCKED.

## 1. Product scope

| Requirement | Status | Evidence |
| --- | --- | --- |
| Reminder, task and document management | PARTIAL | Backend endpoints and stores exist; WPF screens missing. |
| No ERP features | IMPLEMENTED | No accounting, invoicing, payroll, inventory, sales or e-commerce code present. |

## 2. Security

| Requirement | Status | Evidence |
| --- | --- | --- |
| Argon2id password hashing | IMPLEMENTED | Argon2PasswordHasher.cs. |
| Access and refresh token lifecycle | IMPLEMENTED | AccessTokenStore.cs, AuthEndpoints.cs. |
| Refresh rotation and reuse detection | IMPLEMENTED | AuthEndpoints.cs tests. |
| Pairing code entropy, expiry, attempt limits | IMPLEMENTED | PairingCode.cs, PairingEndpoints.cs. |
| Authorization and ownership checks | PARTIAL | Identity endpoints and hardened reminder/backup endpoints; full coverage still needed. |
| DPAPI and Android Keystore | PARTIAL | DpapiKeyProtector.cs exists; Android app missing. |
| Encrypted document storage | IMPLEMENTED | BlobStore.cs uses AES-256-GCM. |
| Audit logging | PARTIAL | Audit tables and some events; full record audit missing. |
| HTTPS certificate pinning | IMPLEMENTED | SetupClient.cs validates service certificate. |
| Rate limiting and account lockout | PARTIAL | Need verification of all endpoints. |
| Safe handling of secrets and recovery data | IMPLEMENTED | Recovery kit base64 API; desktop SaveFileDialog. |

## 3. Windows application

| Requirement | Status | Evidence |
| --- | --- | --- |
| First-run setup and owner account | IMPLEMENTED | FirstRunWizard. |
| Login, logout, session management | MISSING | No WPF login screen beyond wizard. |
| Dashboard | MISSING | No dashboard screen. |
| Reminders and notifications | PARTIAL | Backend exists; no WPF screen. |
| Tasks and calendar | PARTIAL | Backend exists; no WPF screen. |
| Contracts | PARTIAL | Backend exists; no WPF screen. |
| Documents and attachments | PARTIAL | Backend exists; no WPF screen. |
| Vehicles and equipment | PARTIAL | Assets backend exists; no WPF screen. |
| Maintenance schedules | PARTIAL | Backend exists; no WPF screen. |
| Search and filters | PARTIAL | Basic backend search; no WPF screen. |
| Trash and recovery | MISSING | No trash UI or purge job. |
| Settings and user/device management | MISSING | No WPF screen. |
| Backup and restore interface | MISSING | No WPF screen. |

## 4. Document management

| Requirement | Status | Evidence |
| --- | --- | --- |
| Secure upload and download | IMPLEMENTED | RecordEndpoints. |
| Encrypted file storage | IMPLEMENTED | BlobStore. |
| MIME and file-type validation | PARTIAL | Allowlist plus magic-byte checks for uploads. |
| File size limits | IMPLEMENTED | 200 MB limit. |
| Metadata and search | PARTIAL | Basic LIKE search. |
| Preview for supported formats, including PDF | MISSING | No preview code. |
| Attachments linked to records | PARTIAL | Contract/document/task/asset models exist. |
| Trash and safe deletion | PARTIAL | Trash, trash list and 30-day purge endpoints. |
| Audit events | PARTIAL | Need full operation audit. |

## 5. Backup and restore

| Requirement | Status | Evidence |
| --- | --- | --- |
| Encrypted backups | MISSING | Backup zip is not encrypted. |
| Database and document backup | IMPLEMENTED | BackupEndpoints run. |
| Two backup destinations | MISSING | Single destination. |
| Automatic daily backups | MISSING | No scheduler. |
| 30 daily and 12 monthly retention | MISSING | No retention logic. |
| SHA-256 integrity manifests | PARTIAL | Backup SHA-256 stored; no manifest file. |
| Restore workflow | MISSING | No restore endpoint. |
| Restore to another Windows computer | MISSING | Documented only. |
| Failure recovery and interrupted backup handling | PARTIAL | Temp snapshot cleanup only. |

## 6. Android

| Requirement | Status | Evidence |
| --- | --- | --- |
| Kotlin and Jetpack Compose | BLOCKED | No Android SDK/JDK/Gradle. |
| Login and device pairing | BLOCKED | No Android project. |
| Reminders and local notifications | BLOCKED | No Android project. |
| Tasks and calendar | BLOCKED | No Android project. |
| Document access and downloads | BLOCKED | No Android project. |
| Offline local data | BLOCKED | No Android project. |
| Android Keystore | BLOCKED | No Android project. |
| Background synchronization | BLOCKED | No Android project. |
| Outbox for offline changes | BLOCKED | No Android project. |
| Device management and logout | BLOCKED | No Android project. |

## 7. Synchronization

| Requirement | Status | Evidence |
| --- | --- | --- |
| Initial and incremental sync | PARTIAL | Pull endpoint with since cursor. |
| Change sequence pagination | PARTIAL | Limit 500. |
| Offline outbox | MISSING | No outbox store. |
| Idempotent operations | PARTIAL | Idempotency key support in sync push. |
| Tombstones | MISSING | No tombstone handling. |
| Retry and exponential backoff | MISSING | No client retry logic. |
| Conflict detection and 409 handling | PARTIAL | Revision conflict detection returns rejected result. |
| Permission-change handling | PARTIAL | Auth checks on endpoints. |
| Pull-before-push | MISSING | No client orchestration. |
| Device revocation | PARTIAL | Device revoke endpoint exists. |
| Safe recovery after interrupted sync | MISSING | No recovery state. |

## 8. Performance and acceptance

| Requirement | Status | Evidence |
| --- | --- | --- |
| Windows 11 installation and uninstallation | NOT RUN | No hardware. |
| Service startup and restart | NOT RUN | No hardware. |
| Reboot and automatic startup | NOT RUN | No hardware. |
| Notification delivery and activation | NOT RUN | No hardware. |
| Desktop-to-service communication | PARTIAL | SetupClient code exists. |
| Android pairing and notifications | BLOCKED | No Android app. |
| Offline operation and sync recovery | NOT RUN | No device. |
| Backup and restore on another machine | NOT RUN | No restore code. |
| Installer update and rollback | NOT RUN | Updater code exists but not tested. |
| Memory and CPU budgets | NOT MEASURED | No measurement. |
