# COMPANY GUARD — Implementation Plan

**Specification baseline:** COMPANY GUARD — Final Master Specification V1.2  
**Repository:** lunderclub9-gif/compnay  
**Implementation branch:** feature/company-guard-v1  
**Document status:** Proposed implementation plan; owner approval required before product implementation.  
**Release terminology:** Spec 1.2 is the document version. Release 1.0 is the first shippable software release; Release 1.1 contains advanced synchronisation.

## 1. Mission and non-negotiable boundaries

Build a professional, lightweight, local-first reminder, notification, task and document management system for one company. Windows hosts the authoritative workspace. Android is a companion client and must continue firing already-scheduled local reminders while the Windows server is unavailable or switched off.

The product is **not an ERP**. Release 1.0 is limited to:
- Reminders and recurring deadlines, multiple notification offsets and priorities.
- Tasks and assignments.
- Month, week and day calendar views.
- Contracts, statuses and expiry reminders.
- Documents, versions, encryption and native preview.
- Vehicle/equipment records and date-based maintenance reminders.
- User accounts, roles, permissions, device pairing and revocation.
- Android offline operation and Release 1.0 synchronisation.
- Windows toasts and an in-application notification centre.
- Local backups, verified restoration and disaster recovery.

Out of scope: accounting, invoicing, bookkeeping, payroll, inventory/stock management, purchase orders, CRM/sales pipelines, HR records, e-commerce and full project management.

Core constraints:
- No mandatory cloud, subscription, relay or third-party push service.
- No Electron, WebView, embedded browser, permanent Android foreground service or polling loop.
- Service owns the database; Desktop and Android are clients.
- Android local alarms continue when the server is off.
- Release 1.0 synchronisation has explicit conflict handling, not automatic field merge.
- French-only user interface for Release 1.0; all strings externalised from the first commit. Arabic resource set may be prepared but remains disabled.
- A recommendation, estimate or performance target is never an implementation result. Record actual evidence.

## 2. Repository baseline and Git policy

The repository audit is in docs/REPOSITORY_AUDIT.md. Baseline main commit: 03bea438ae747247e67e71227baede85d4597809.

- Create feature/company-guard-v1 from the verified main commit.
- All work for this plan stays on that feature branch.
- The first PR contains only the four planning documents.
- Never commit to or merge into main without explicit owner approval.
- Never force-push, rewrite history, delete branches, remove data or change repository settings without approval.
- Re-check the branch head before each write operation.
- The documentation PR is not approval to start M1. V1.2 itself is marked awaiting owner approval.

## 3. System architecture

| Process | Session | Responsibility | Resource target |
|---|---|---|---|
| CompanyGuard.Service.exe | Session 0, dedicated service account | SQLite, scheduler, API, encrypted blob store, backup, sync endpoint, audit | <90 MB idle working set |
| CompanyGuard.Desktop.exe | Interactive user session | WPF/MVVM interface; HTTPS API client over loopback; never opens database | <180 MB working set |
| CompanyGuard.Notifier.exe | One per logged-in user session | Blocking named-pipe client; renders Windows notifications; routes clicks | <25 MB |
| CompanyGuard.Updater.exe | Elevated, on demand | Staged binary swap, backup, migration, health check, rollback | Transient |
| Android application | Phone | Compose UI, Room cache, Keystore-protected secrets, local alarms, outbox | <120 MB |

### 3.1 Process rules

- One Windows service process; updater runs only on demand.
- Desktop uses pinned HTTPS at https://127.0.0.1:<port>; it never opens SQLite.
- Notifier has no normal application window, no tray icon and no polling timer. It blocks on a named pipe.
- Service schedules and persists notifications. A per-user Notifier renders them in the interactive session; Session 0 never tries to display a toast.
- Service uses one armed timer for the earliest pending occurrence and rearms it after each fire.
- File changes use a debounced watcher.
- Android has no permanent foreground service and no persistent socket.

### 3.2 Loopback and LAN API bindings

| Listener | Address | Client | Rule |
|---|---|---|---|
| Loopback | https://127.0.0.1:<port> | Desktop; limited local health/handshake clients | Pinned certificate; Desktop does not access database files |
| LAN | https://<LAN-address>:7443 by default | Paired Android devices | Configurable port; TLS issued by private CA; same local network for first pairing |

The service binds only to loopback and the configured LAN interface. No UPnP, no automatic port forwarding and no inbound-internet dependency. The installer creates one firewall rule for the configured port and the uninstaller removes that rule. Remote access is optional and uses a company-operated WireGuard or Tailscale tunnel if the owner accepts it; it is not a built-in relay or a subscription. CGNAT and Wi-Fi client isolation are explained in French.

The private CA certificate covers loopback and the current LAN address. When the LAN IP changes, the CA reissues the certificate for the new address while preserving the documented trust continuity; the exact renewal and pin-rotation protocol must be tested before implementation is considered complete. Pairing uses a QR payload containing server address, certificate fingerprint and pairing code, with manual entry as fallback.

## 4. Technology baseline

| Area | Proposed technology | Notes |
|---|---|---|
| Windows | C# / .NET 10 LTS, WPF | Native Windows desktop and service |
| Desktop architecture | MVVM + CommunityToolkit.Mvvm | Source-generated properties/commands; avoid unnecessary reflection |
| Service host | ASP.NET Core hosted Windows Service | Kestrel local API |
| Persistence | SQLite + Microsoft.Data.Sqlite | Hand-written, forward-only SQL migrations; no EF Core in the proposed lightweight design |
| Android | Kotlin + Jetpack Compose | Native Android UI |
| Android data | Room / SQLite | Encrypted local cache; Android Keystore-protected key material |
| Android work | WorkManager and AlarmManager | WorkManager for deferrable sync; AlarmManager for reminder delivery where permission permits |
| Testing | xUnit, integration/contract/performance harnesses, Android instrumentation | Every acceptance result recorded |
| Installer | WiX Burn or Inno Setup | ADR-005 remains a comparative decision until installer spike |

All dependency versions, licenses, platform support and runtime requirements must be verified at implementation time and recorded in ADRs. The free/no-mandatory-subscription product principle is binding.

## 5. Directory structure

    docs/
      REPOSITORY_AUDIT.md
      IMPLEMENTATION_PLAN.md
      ARCHITECTURE_DECISIONS.md
      TRACEABILITY_MATRIX.md
      adr/
      runbook/
    src/
      CompanyGuard.Domain/
        entities/
        permissions/
        recurrence/
      CompanyGuard.Data/
        sqlite/
        migrations/
        repositories/
      CompanyGuard.Service/
        host/
        scheduler/
        api/
        blobs/
        backup/
        pipe/
        audit/
      CompanyGuard.Contracts/
        dto/
        errors/
      CompanyGuard.Desktop/
        views/
        viewmodels/
        resources/fr/
        themes/
      CompanyGuard.Notifier/
        pipe-client/
        toast/
        click-routing/
      CompanyGuard.Updater/
      CompanyGuard.Installer/
    android/
      app/
      core/
      data/
    tests/
      unit/
      integration/
      performance/
      contract/
      android/

No code files or project scaffolding are part of the documentation-only PR.

## 6. Security, identity and pairing requirements

- Username/password; minimum password length 10; breached/common password blocklist.
- Argon2id: per-user salt, memory 64 MB, 3 iterations, parallelism 4.
- Windows Hello optionally unlocks a locally stored session; it does not replace first sign-in password or remote authentication.
- Five failed attempts per 15 minutes trigger temporary account/device lockout.
- Access token lifetime 15 minutes; refresh token lifetime 30 days, rotated on every use and stored in DPAPI on Windows / Android Keystore on Android.
- Reuse of a refresh token revokes that device family and creates an audit event.
- Lock, sign out and revoke-this-device are separate actions.
- Pairing code format CG-XXXX-XXXX using Crockford Base32 without I, L, O, U; 40-bit entropy; five-minute lifetime; single use; five wrong attempts invalidate it; rate limits as specified in V1.2; store a salted hash only; plaintext never persisted or logged.
- Every API call performs server-side permission checks. UI visibility is not an authorization mechanism.
- Revocation cannot erase already downloaded phone data. This limitation and the four V1.2 compensating controls must be shown to the owner and documented.

All D1–D7 choices remain pending. Conditional behaviours are labelled [PENDING Dn] and must not be implemented as approved defaults.

## 7. Windows notifications

The Service owns occurrence calculation, durable queue state, earliest-due timer and per-user wake-up. The interactive Notifier owns toast rendering through Windows App SDK AppNotificationManager using a registered AUMID. Notifier sends delivery acknowledgements over a named pipe. When no Notifier is connected, items stay queued and a single summary is delivered at next logon. The Desktop may host the renderer as a fallback while open; it is not required to remain running.

Queue states: pending, delivered, acknowledged, failed. Duplicate prevention is enforced by a unique constraint on (occurrence_id, device_id, offset). Priority and quiet-hours behaviour follow V1.2 §6.5. The seven notification-specific checks are separately tracked in docs/TRACEABILITY_MATRIX.md.

## 8. Android Release 1.0 data and synchronisation

Release 1.0 guarantees no silent loss, accepts offline writes locally before network operations, and tells the user when a conflict occurs. It does not provide field-level merge or real-time propagation.

### 8.1 Local data policy

- Reminders: all permitted records.
- Occurrences: rolling 60-day window.
- Tasks: all open tasks and 90 days of closed tasks.
- Contracts: metadata.
- Documents: metadata (name, size, checksum, version); document blobs on demand with a 50 MB LRU cache.
- Outbox and a single sync-state row: last_pulled_seq, last_sync_at, schema_version.

### 8.2 Initial sync

1. Pull reference data first (users, roles, settings).
2. Pull records in pages of 500 ordered by change_seq.
3. Persist last_pulled_seq only after the page commits, so interruption resumes without a gap.
4. Download metadata, not document binaries.
5. Fill occurrences 60 days ahead.
6. Show progress and allow cancellation; target under 90 seconds on LAN.

### 8.3 Offline writes and Outbox

Offline-created records receive a UUIDv7 on the device; no temporary ID or later ID rewrite. Write the local row and an outbox row atomically. New rows use pending_create; edits capture base_revision; unsynchronised rows show a grey dot and “Non synchronisé”. Deleting a never-synchronised record deletes its local row and outbox item without a server call.

Outbox fields: id, entity_type, entity_id, operation, payload_json, base_revision, idempotency_key, attempts, next_attempt_at, status. Ordering is FIFO globally with strict per-entity ordering. Idempotency keys are UUIDv7 and retained server-side for 30 days. Batch size is at most 100 operations.

- Acknowledged: return revision and change_seq, then remove the outbox row.
- Rejected due to revision conflict: return 409 with current record and move operation to conflict state.
- Forbidden due to changed permissions: return 403, discard the operation and explain in French.

### 8.4 Retry, pull and conflicts

Backoff: 2 seconds, 5 seconds, 15 seconds, 60 seconds, 5 minutes, 15 minutes, then hourly; never faster than 2 seconds. Connectivity is inferred from request results, not a permanent network monitor. Network failure never deletes the outbox row. After five failed attempts show “en attente de réseau” and allow manual retry. Airplane mode, Wi-Fi changes and captive portals follow the same retry path.

On every successful connection: pull since last_pulled_seq before push. Server ordering is authoritative; device clocks are display-only. If base_revision is stale and server record changed, return 409 with current version. UI shows “Cette fiche a été modifiée sur un autre appareil” with both versions and actions “Garder ma version” / “Utiliser la version du serveur”. Both versions enter audit history. Tombstones win over edits; preserve the local edit as a conflict note.

### 8.5 Offline and downtime limits

- Two devices editing different records: normal.
- Two devices editing the same record: second push receives 409.
- A phone offline for a week: pull first and present conflicts one at a time.
- Server off: cached data remains readable, local alarms fire, outbox accumulates and a grey “Serveur injoignable” banner appears.
- No sync for 45 days: warn that future reminders may be incomplete.
- No automatic merge, no real-time propagation, no background sync more often than every 15 minutes, tombstone-wins deletion.

These limitations are explicit Release 1.0 behaviour, not defects to silently “fix”. Advanced merge and change feed are Release 1.1.

## 9. Android alarm and permission handling

Request exact-alarm access at the appropriate point with French explanation. If granted, use exact allow-while-idle scheduling for each occurrence inside the rolling 60-day window. If refused, fall back to inexact scheduling, show a visible warning that reminders may be late, and provide a path to Android settings. Never claim exact delivery when permission is absent.

Re-arm alarms after reboot, application update and time-zone change. No permanent foreground service or persistent socket. Document OEM battery-management guidance and test on the target phone. Record the exact-alarm permission state in diagnostics.

## 10. Encryption, blob storage and recovery

### 10.1 Storage protections from V1.2 §5.3

| Path | Content | Protection |
|---|---|---|
| C:\ProgramData\CompanyGuard\db | SQLite database, WAL | ACL: service account only |
| C:\ProgramData\CompanyGuard\blobs | Encrypted content-addressed blobs | AES-256-GCM, unique nonce |
| C:\ProgramData\CompanyGuard\pki | Private CA and server certificate | DPAPI machine scope |
| C:\ProgramData\CompanyGuard\backups | Encrypted archives and manifests | DEK plus recovery kit |
| %LOCALAPPDATA%\CompanyGuard | Client cache, DPAPI-protected refresh token, logs | User profile |

Do not silently change these locations or protections. Windows SQLite protection is the specified service-account-only ACL. Android local database encryption uses a Keystore-protected key. BitLocker is strongly recommended to reduce exposure if the PC is stolen.

### 10.2 Chunked streaming

- Blob transfer is streamed in 64 KB chunks.
- No 200 MB document is buffered in memory.
- Verify integrity while streaming; validate upload metadata and prevent path traversal.
- Each chunk authenticates its position and blob/version identity as associated data.
- Preserve content-addressed deduplication only where encryption/key semantics remain safe.
- GCM nonce uniqueness is a critical invariant. A simple 32-bit random per-object prefix is not, by itself, a deterministic uniqueness guarantee across an unlimited number of objects sharing one key.

**Proposed ADR-004 implementation direction:** derive a distinct per-blob-version AES-256 key from the root DEK using HKDF-SHA-256 with a unique persisted blob-generation identifier as context; use a monotonic 96-bit counter for chunk nonces starting at zero for that derived key; never reuse a generation identifier/key; fail closed before counter exhaustion; generate a new generation/key for re-encryption or restored rewrites. The exact derivation/context encoding, header authentication, key rotation and crash/retry behaviour must be reviewed and tested before code. This is an implementation design proposal, not a change to the product requirement “AES-256-GCM, unique nonce”.

Required tests: encrypt a maximum 200 MB blob and assert no repeated nonce under a given key; tamper with, reorder, truncate and move a chunk across blobs and assert authentication failure; simulate interruption/retry/restore; verify re-encryption uses a new generation key.

### 10.3 Recovery guarantees

| Mechanism | Protects | Recovers | Cannot do |
|---|---|---|---|
| Account password | Application access | Nothing; it is only an authentication factor | Decrypt documents |
| Reset code (12 words, first run) | Account access | Forgotten password, offline | Decrypt data if the key is lost |
| Recovery kit file | DEK | Decryption on any machine | Recover data never backed up |
| Token revocation | Active sessions | Stops a device | Erase downloaded data |
| Backup archive | Workspace | Everything on replacement hardware, with the kit | Restore anything if the kit is lost |

The one irreversible case is loss of the recovery kit followed by failure of the PC. Recovery on a different physical PC is a Release 1.0 gate: verify archive manifest, schema, row counts and blob checksums; generate a new private CA; re-pair phones; produce a restore report. Revocation cannot erase already-cached phone data; explain the four compensating controls from V1.2.

## 11. Database and migrations

### 11.1 Core entities

The 27 V1.2 entities are: User, Role, Permission, RecoveryCode, Device, DeviceSession, PairingKey, AuthEvent, Reminder, ReminderOccurrence, NotificationQueue, NotificationPreference, Task, TaskItem, Contract, Document, DocumentVersion, Blob, Asset, MaintenanceRecord, Tag, EntityTag, AuditEvent, SyncLog, ChangeLog, BackupRecord and AppSetting.

Every syncable table carries: id (UUIDv7), revision, updated_at_utc, deleted_at, origin_device_id and change_seq. Document versions are separate rows so superseded documents/contracts remain retrievable. AuditEvent is append-only and hash-chained; ChangeLog has a monotonic change_seq per committed row version.

### 11.2 Migration policy

- Numbered, forward-only SQL migration files.
- PRAGMA user_version is the authoritative schema version.
- Apply each migration transactionally.
- Create an automatic pre-migration backup.
- Refuse startup if database schema is newer than the binaries (T30).
- No destructive migration or data purge without written owner approval.
- Test upgrade, interrupted migration, rollback/recovery and backup integrity.

### 11.3 Proposed migration grouping

| Migration | Milestone | Tables |
|---|---|---|
| 0001_core | M1 | User, Role, Permission, AppSetting, AuditEvent, AuthEvent, BackupRecord, RecoveryCode |
| 0002_identity | M2 | Device, DeviceSession, PairingKey, NotificationQueue, NotificationPreference |
| 0003_schedule | M3 | Reminder, ReminderOccurrence; unique occurrence/device/offset index |
| 0004_records | M4 | Contract, Document, DocumentVersion, Blob, Task, TaskItem, Asset, MaintenanceRecord, Tag, EntityTag, ChangeLog, SyncLog |

Migration order is a proposal to be checked against entity foreign keys and acceptance tests before implementation.

## 12. API contract outline

Base prefix: /api/v1. Errors use stable machine codes and French user-facing messages. Every endpoint enforces server-side authorization.

| Group | Planned endpoints |
|---|---|
| Auth | POST /auth/login, /auth/refresh, /auth/logout, /auth/unlock/hello; GET /auth/me |
| Pairing | POST /pairing/keys, POST /pairing/redeem |
| Devices | GET /devices; DELETE /devices/{id}; POST /devices/{id}/wipe |
| Reminders | GET/POST /reminders; GET/PATCH/DELETE /reminders/{id}; POST /reminders/{id}/snooze; POST /reminders/{id}/complete |
| Occurrences | GET /occurrences |
| Notifications | GET/PATCH /notifications |
| Work records | /tasks, /contracts, /documents, /assets, /maintenance, /calendar |
| Documents | /documents/{id}/versions and streamed /documents/{id}/blob |
| Sync | POST /sync/pull; POST /sync/push (max 100 operations; idempotency key; 409 returns current record) |
| Administration | /admin/users |
| Backup | POST /backup/run; GET /backup/list; POST /backup/restore |
| Audit and health | GET /audit/verify; GET /health |

Access token: 15 minutes. Refresh token: 30 days, rotated. Idempotency records retained 30 days. Blob bodies streamed in 64 KB chunks. Exact HTTP methods and DTOs must be specified in the API contract before each endpoint is implemented.

## 13. Visual and language requirements

- Release 1.0 interface language is French only: labels, errors, help, dates, notifications and empty states.
- All strings are externalised from the first commit. An Arabic (Algeria) resource set may be prepared but stays disabled until translation/review.
- Use the fixed French glossary: “échéance”, “contrat”, “véhicule”, “maintenance”, “rapport”.
- Native French business-language review is required at M2.
- Eight interface previews in V1.2 §16 must be mapped to concrete WPF and Compose screens/states.
- Design uses clear hierarchy, restrained motion, high contrast, no blur/acrylic/Mica, no decorative video, no large shadows. Animations only opacity/transform, 120–220 ms, disabled for reduced motion.
- D6 controls the chosen palette only. Build palette-agnostic design tokens before D6; do not write a selected theme file until the decision is resolved.

## 14. Hardware, performance and dataset

Minimum supported: Windows 11, 4 GB RAM, Intel N100-class 4-core CPU, SSD. Recommended: 8 GB RAM and SSD. Under 4 GB, mechanical disk only or 32-bit Windows are unsupported.

### 14.1 Mandatory test dataset

3 users, 4 devices, 10,000 reminders over three years, 2,000 documents averaging 400 KB, 500 contracts, 120 vehicles, 50,000 audit rows. Empty-database performance is not evidence.

### 14.2 Targets (targets, not results)

| Metric | Target |
|---|---|
| Service idle private working set | <90 MB after 24 h with no client |
| Service memory after startup | <70 MB at 60 seconds |
| Service memory under load | <150 MB |
| Service idle CPU | <0.5% average |
| Service CPU during sync | <12% average |
| Idle disk writes | 0 bytes/hour, excluding 5-minute heartbeat |
| Dashboard | <800 ms with required dataset, cold cache |
| Desktop startup | <1 s to first window; <4 s to interactive |
| Service startup | <3 s to first health response |
| Notification reliability | 99.9% within 60 seconds; zero duplicates |
| Android battery | <2% per 24 h over 48 h test |
| Android cold start | <2 s |
| 200 MB upload | <8 MB increase in service memory |
| Document search | <300 ms over 2,000 documents |
| Initial Android sync | <90 s on LAN |

### 14.3 Measurement protocol

1. Physical N100-class device, 4 GB RAM and SSD; VM results do not pass a gate.
2. Record private working set every 5 minutes for 24 hours. Positive slope above 1 MB/hour blocks the gate.
3. Measure service CPU through Performance Monitor.
4. Measure startup from process creation to first rendered frame and separately to first data.
5. Dashboard: full dataset, cold cache, three runs, median.
6. Notification reliability: reconcile occurrence table against delivery queue and count duplicates.
7. Android battery: dumpsys batterystats over 48 hours, screen off, default settings, not charging.
8. Record machine model, Windows build, dataset version and date in traceability matrix.
9. Regression above 15% from the previous milestone blocks the gate until explained in writing.

## 15. Milestone plan — 17 fields per milestone

V1.2 §18/§23 specifies eight canonical fields. The project brief requests additional planning detail. The plan therefore uses 17 columns: the eight V1.2 fields plus nine brief additions. This mapping is explicit; it does not rewrite the source specification.

| # | Planning column | Source / mapping |
|---:|---|---|
| 1 | Objectives | V1.2 Objectives |
| 2 | Required components | V1.2 Components |
| 3 | Dependencies | V1.2 Dependencies |
| 4 | Deliverables | V1.2 Deliverables |
| 5 | Security requirements | V1.2 Security |
| 6 | Performance requirements | V1.2 Performance |
| 7 | Acceptance tests | V1.2 Acceptance tests |
| 8 | Exit criteria | V1.2 Exit criteria |
| 9 | Existing code to reuse | Brief addition; currently none |
| 10 | Project/folder structure | Brief addition |
| 11 | Database changes | Brief addition |
| 12 | API endpoints | Brief addition |
| 13 | UI screens | Brief addition; map to V1.2 §16 |
| 14 | Unit/integration tests | Brief addition; distinct from acceptance tests |
| 15 | Risks | Brief addition; per-milestone risk slice |
| 16 | Estimated effort | V1.2 estimate |
| 17 | Decision gates | Brief addition; D1–D7 pending controls |

### M1 — Foundation (estimated 2 weeks)

| Field | Plan |
|---|---|
| 1 Objectives | Repository that builds, installs and restores; no business feature |
| 2 Required components | Solution skeleton, CI, Windows service host, private CA, DEK/recovery-kit library, logging, design-token primitives, French resource framework, installer spike |
| 3 Dependencies | None |
| 4 Deliverables | Buildable solution; installer prototype; service starts automatically; first-run shell; recovery-kit export and verification; HTTPS health endpoint; logs |
| 5 Security requirements | Argon2id foundation; DPAPI machine-scope key protection; fail-closed startup; TLS with private CA; no secret in configuration; data ACLs |
| 6 Performance requirements | Service idle <90 MB; CPU <0.5%; no idle writes except allowed heartbeat; startup <3 s; measure on physical N100/4 GB |
| 7 Acceptance tests | T01, T02, T28 |
| 8 Exit criteria | Non-technical user installs on clean Windows 11 without terminal, verifies Recovery Kit, and service survives reboot |
| 9 Existing code to reuse | None; repository audit found README only |
| 10 Project/folder structure | Create docs, src Domain/Data/Service/Contracts/Desktop/Notifier/Updater/Installer, android and tests layout; no unrelated modules |
| 11 Database changes | 0001_core: User, Role, Permission, AppSetting, AuditEvent, AuthEvent, BackupRecord, RecoveryCode |
| 12 API endpoints | GET /api/v1/health; foundation only |
| 13 UI screens | Installer, first-run wizard, Recovery Kit export/verification, empty French application shell; palette tokens remain palette-agnostic pending D6 |
| 14 Unit/integration tests | Key wrapping and recovery-kit round-trip; service startup/recovery; configuration fails closed; migration harness bootstrap |
| 15 Risks | Installer technology, toast platform feasibility spike, DPAPI/recovery portability, 4 GB memory budget; BitLocker theft risk |
| 16 Estimated effort | 2 weeks |
| 17 Decision gates | D2 controls skip/no-skip UX; D6 does not block token structure; all seven decisions remain pending |

### M2 — Identity, sessions, pairing and notifications (estimated 3 weeks; conditional)

| Field | Plan |
|---|---|
| 1 Objectives | Identity, persistent login, device pairing and Session 0 notification architecture |
| 2 Required components | Login, Hello unlock, token rotation, lock screen, reset code, pairing keys, device list, Notifier, notification queue, named-pipe protocol |
| 3 Dependencies | M1 |
| 4 Deliverables | Working login/session; pairing; device management; Windows toasts with Desktop closed; notification centre and delivery acknowledgement |
| 5 Security requirements | Refresh-token reuse detection; rate limits; salted pairing-code hashes; server-side permissions; audit overrides; device revocation |
| 6 Performance requirements | Notifier <25 MB; no polling; notification within 60 s of due time |
| 7 Acceptance tests | T03–T12 plus N01–N07 |
| 8 Exit criteria | Phone pairs under two minutes; toast appears when Desktop closed; revoked phone blocked within 15 minutes; no password prompt after Windows restart |
| 9 Existing code to reuse | None |
| 10 Project/folder structure | Service auth/pairing/pipe modules; Notifier pipe-client/toast/click routing; Desktop login/device/notification views |
| 11 Database changes | 0002_identity: Device, DeviceSession, PairingKey, NotificationQueue, NotificationPreference |
| 12 API endpoints | /auth/login, /auth/refresh, /auth/logout, /auth/unlock/hello, /auth/me; /pairing/keys, /pairing/redeem; /devices; /notifications |
| 13 UI screens | Login, Hello unlock, lock, reset code, device list, pairing, notification centre, French security states |
| 14 Unit/integration tests | Argon2 verification; refresh rotation and reuse; pairing single-use/expiry/attempts; pipe SID validation/ack; permission tests |
| 15 Risks | Session 0 errors, notifier suppressed by policy, Windows toast registration; pending D1/D3/D5; D4 controls entire milestone |
| 16 Estimated effort | 3 weeks, conditional on D4 |
| 17 Decision gates | D4 must be resolved before M2 starts. If rejected, auth/pairing move to Release 1.1 and Release 1.0 ships without phones. D1, D3 and D5 remain pending for their affected slices |

### M3 — Reminders, recurrence and calendar (estimated 3 weeks)

| Field | Plan |
|---|---|
| 1 Objectives | Deliver the core reminder and deadline experience |
| 2 Required components | Reminder lifecycle, recurrence, occurrence generation, offsets, snooze/postpone, notification centre, calendar, Android local alarms |
| 3 Dependencies | M2 |
| 4 Deliverables | Reminder CRUD, recurrence engine, occurrence table, calendar, grouped notification centre/history, Android alarm scheduling |
| 5 Security requirements | Permission checks on every endpoint; unique occurrence constraint; no duplicate delivery |
| 6 Performance requirements | Dashboard <800 ms; occurrence generation for 10,000 reminders <50 ms |
| 7 Acceptance tests | T13, T14, T27 |
| 8 Exit criteria | Daily reminder delivers exactly once per day through a week of restarts and a DST change, with no misses or duplicates |
| 9 Existing code to reuse | None |
| 10 Project/folder structure | Domain recurrence engine; Service scheduler; Data occurrence repositories; Desktop calendar/reminder screens; Android alarm/data modules |
| 11 Database changes | 0003_schedule: Reminder, ReminderOccurrence and uniqueness index |
| 12 API endpoints | GET/POST/PATCH/DELETE /reminders; POST snooze/complete; GET /occurrences; GET/PATCH /notifications; GET /calendar |
| 13 UI screens | Dashboard, reminder list/detail/form, month/week/day calendar, notification centre, recurrence and offset editor |
| 14 Unit/integration tests | Recurrence boundary matrix; DST skipped/repeated local times; timezone change; restart recovery; uniqueness/race tests |
| 15 Risks | DST and timezone edge cases, Android exact-alarm permission denial, OEM battery restrictions, missed notification risk |
| 16 Estimated effort | 3 weeks |
| 17 Decision gates | M2 must have passed its exit gate. D4 affects whether Android alarm portion is in Release 1.0; D6 only blocks final palette choice |

### M4 — Contracts, documents, tasks and assets (estimated 3 weeks)

| Field | Plan |
|---|---|
| 1 Objectives | Deliver the company records layer without drifting into ERP |
| 2 Required components | Contract lifecycle, encrypted blob store, document versioning/preview/archive, tasks, assets and maintenance |
| 3 Dependencies | M1 and M2; M3 for expiry reminders |
| 4 Deliverables | Document upload/version/preview/archive; contract lifecycle and expiry reminders; tasks; asset registry; maintenance schedule |
| 5 Security requirements | AES-256-GCM chunked encryption; integrity verification during streaming; upload validation; path traversal prevention; permission checks; hash-chained audit |
| 6 Performance requirements | 200 MB upload raises Service memory by <8 MB; document search <300 ms over 2,000 documents |
| 7 Acceptance tests | T20, T21, T24, T26 |
| 8 Exit criteria | Contract uploaded, versioned, previewed and printed; prior version readable; expiry reminder fires once |
| 9 Existing code to reuse | None |
| 10 Project/folder structure | Service blobs/audit; Data document/version repositories; Desktop contract/document/task/asset/maintenance views |
| 11 Database changes | 0004_records: Contract, Document, DocumentVersion, Blob, Task, TaskItem, Asset, MaintenanceRecord, Tag, EntityTag, ChangeLog, SyncLog |
| 12 API endpoints | /contracts; /documents (+versions and streamed blob); /tasks; /assets; /maintenance; /audit/verify |
| 13 UI screens | Contract list/detail/editor; document library/version history/preview; task board/list; asset register; maintenance schedule |
| 14 Unit/integration tests | Blob round-trip/authentication; chunk tamper/reorder/truncate; dedup; version immutability; audit tamper; Unicode round-trip; path traversal |
| 15 Risks | GCM nonce reuse, large-file memory growth, corrupt version chain, scope creep; key rotation and restore interactions |
| 16 Estimated effort | 3 weeks |
| 17 Decision gates | M1/M2 required; M3 is needed for expiry reminders. ADR-004 must be reviewed before production blob encryption. No ERP modules |

### M5 — Android, backup and restoration (estimated 3 weeks; conditional on D7)

| Field | Plan |
|---|---|
| 1 Objectives | Deliver mobile companion and disaster-recovery safety net |
| 2 Required components | Compose app, cache, outbox, conflict screen, backup to two destinations, restore drill, disaster runbook |
| 3 Dependencies | M3 and M4; D4 determines whether the Android/auth portion is in Release 1.0 |
| 4 Deliverables | APK; encrypted offline cache; alarms; Release 1.0 sync; backup engine; restore report; runbook |
| 5 Security requirements | Keystore-protected tokens/keys; encrypted Android cache; revocation handling; no plaintext document cache; encrypted backup |
| 6 Performance requirements | Android <2% battery per 24 h; cold start <2 s; initial LAN sync <90 s |
| 7 Acceptance tests | T09, T15–T19, T22–T25, T29, T30 |
| 8 Exit criteria | Restore on a different physical PC reproduces all data; revoked phone cannot read new data; phone reminder fires with server off; all Release 1.0 tests recorded |
| 9 Existing code to reuse | None |
| 10 Project/folder structure | android/app, core, data; Service sync/backup; Desktop backup/device status and conflict support |
| 11 Database changes | Complete sync metadata, outbox/idempotency/sync-log support; validate migration compatibility and restore procedure |
| 12 API endpoints | /sync/pull, /sync/push; /backup/run, /backup/list, /backup/restore; device revoke/wipe |
| 13 UI screens | Android home/reminders/tasks/cache status/conflict; Windows backup status/restore/device status; French warning states |
| 14 Unit/integration tests | Outbox ordering/retry/idempotency; conflict and tombstone; revoked device; Android Keystore/alarms; backup verification; physical restore drill |
| 15 Risks | Device OEM alarm suppression, sync conflict confusion, missing second backup destination, kit custody, data loss if restore untested |
| 16 Estimated effort | 3 weeks, conditional on D7 and D4 |
| 17 Decision gates | D7 must be resolved before M5 scope and Release 1.0 schedule are fixed. If D7 is rejected, Release 1.0 extends by four weeks. D4 rejection moves auth/pairing/phone scope to Release 1.1 |

### Release 1.1 — Advanced synchronisation (estimated 4 weeks)

Starts only after every M5 exit criterion and every Release 1.0 acceptance test passes. Adds cursor change feed, SignalR push, field-level merge matrix, conflict-resolution interface and staged rollout channels. It must preserve conflict records for audit, handle permission reductions explicitly, sync 1,000 changes in under 5 seconds and avoid idle-metric regression.

## 16. Milestone dependency graph

- M1 → M2 → M3 → M5
- M2 → M4 → M5
- M4 requires M3 only for contract expiry reminders; a one-week overlap is possible only if the owner accepts the schedule risk.
- Release 1.1 is blocked until all M5 gates and Release 1.0 acceptance tests pass.

## 17. Pending decision register and gates

All seven decisions are **PENDING**. A recommendation is not approval. No pending branch is silently selected.

| ID | Decision | Recommended branch | Gate point | If not approved |
|---|---|---|---|---|
| D1 | Administrator may bind pairing key to another user | Approve with audit and confirmation | M2 pairing slice | Key binds only to currently signed-in account |
| D2 | Recovery Kit export mandatory with no skip | Approve | M1 first-run wizard | Skip option exists with permanent red warning |
| D3 | Automatic lock after 10 minutes idle | Approve | M2 session slice | Lock remains manual |
| D4 | Authentication and pairing included in Release 1.0 (+2 weeks) | Approve | Before M2 starts | Move auth/pairing to Release 1.1; Release 1.0 ships without phones |
| D5 | Administrator may reset an employee password without old password | Approve | M2 admin slice | Reset requires employee's own reset code |
| D6 | Bleu Gardien official visual identity | Approve | Before selected theme file is written | Alternative palette adopted; token structure stays palette-agnostic |
| D7 | Advanced sync deferred to Release 1.1 | Approve | Before M5 scope and Release 1.0 schedule are fixed | Release 1.0 delivery extends by four weeks |

### 17.1 Conditional schedule

- D4 approved: M2 includes authentication/pairing in Release 1.0 and schedule includes the specified +2 weeks.
- D4 not approved: M2 auth/pairing moves to Release 1.1; Release 1.0 ships without phones. Do not quietly build a partial phone experience.
- D7 approved: advanced sync stays in Release 1.1 after M5.
- D7 not approved: extend Release 1.0 delivery by four weeks and revise the milestone schedule before M5.
- D6 affects palette selection only, not the existence of design tokens.
- D1, D2, D3 and D5 affect only the named feature slices as detailed above.

## 18. Environment questions for the runbook

These facts are required to finish the operational runbook and deployment assumptions; they do not block documentation-only work. Record answers before production deployment:
1. Will the server PC remain powered during working hours; is a UPS available?
2. How many named users and Android devices are expected in year one?
3. Is remote access required at launch; is a company-operated WireGuard or Tailscale tunnel acceptable?
4. Will BitLocker be enabled on the server PC?
5. Maximum document size and expected storage after one year?
6. Who physically holds the Recovery Kit, and where is it stored?
7. Who holds the update signing key, and on which offline medium?
8. Is an Arabic interface required within twelve months?
9. Is there a paper/Excel process to import at launch?
10. Which authority declaration applies to employee personal data under Law 18-07, and who will file it? This is an operational/legal question for the owner and a qualified adviser, not legal advice from the project.

## 19. Risk register

| Risk | Severity | Mitigation / gate |
|---|---|---|
| Recovery Kit lost and PC fails | Critical | Verified export; monthly custody confirmation; T22 restore |
| PC stolen without BitLocker | Critical | Strongly recommend BitLocker; kit stored off-PC; state exposure in runbook; T22 |
| Recovery Kit stored on same stolen PC | Critical | Physical custody outside server PC; monthly confirmation |
| Signing-key compromise | Critical | Offline key, hardware token, documented rotation before first release |
| GCM nonce reuse | Critical | Per-generation key separation, monotonic counter, fail-closed exhaustion, dedicated tests |
| Notifier suppressed by policy | High | Logon task, Desktop fallback, T10/T11 and N01/N04 |
| Android OEM kills alarms | High | Exact-alarm request, honest degraded mode, vendor guidance, T29 |
| Windows toast API / Notifier budget unproven on 4 GB N100 | High | M1 spike on real hardware before Notifier build |
| Conflict screens confuse users | Medium | Explicit two-version conflict workflow; user chooses; merge deferred |
| Performance targets missed on N100 | Medium | Measure at M1; renegotiate only with owner, never silently relax |
| Scope creep toward ERP | High | Closed scope list and change control |
| French-only market limitation | Medium | Externalise strings from first commit |
| Power cut during write | Medium | SQLite WAL, backup; UPS recommended |

## 20. Definition of done and reporting

A milestone is complete only when:
- Deliverables exist and are usable; no fake buttons, placeholder flows or simulated security.
- Unit, integration, contract and acceptance tests required for that milestone are run and results recorded.
- Performance/security gates are measured on appropriate hardware or devices.
- Traceability matrix includes machine, build, dataset, date, result and evidence.
- French UI copy, errors and empty states are reviewed.
- Risks and unresolved owner decisions are reported.
- User-visible claims match demonstrated behaviour.

After each milestone report: changed files, features completed, features remaining, known issues, test results/evidence, decisions requiring owner approval, risks and recommended next step. Do not start a subsequent milestone before the current one is reviewed.

## 21. Approval state

This document is an implementation plan, not a product approval. The owner must explicitly approve COMPANY GUARD V1.2 and its relevant pending decisions before the corresponding implementation work begins. The initial documentation PR may be reviewed independently; it must not be merged without the owner's approval.