# COMPANY GUARD — Implementation Plan

| Item | Value |
| --- | --- |
| Specification | COMPANY GUARD — Final Master Specification V1.2 (12 December 2026) |
| Repository | `lunderclub9-gif/compnay` |
| Branch | `feature/company-guard-v1` |
| Date | 12 December 2026 |
| Status | Plan only. No application code written. Awaiting owner approval |
| Release 1.0 | Milestones M1 to M5 |
| Release 1.1 | Advanced synchronisation, only after every M5 exit criterion and all release 1.0 acceptance tests pass |

## 1. How to read this plan

1. The specification is the authority. This plan adds no feature and removes none.
2. Every milestone is described with the **8 fields V1.2 §18 mandates**, plus the **9 fields the brief adds**, for 17 fields. The mapping is in §9.
3. All seven owner decisions (D1–D7) stay PENDING. Two of them change the schedule: D4 before M2, D7 before M5 scope. See §22.
4. Every performance figure is a **target**, never a result. A target without a recorded run on real hardware is unverified.

## 2. Scope

**In release 1.0 (closed list, V1.2 §2.3):** reminders and recurring deadlines with multiple offsets; tasks and assignments; calendar month, week, day; contracts with statuses and expiry reminders; documents with versions, encryption and native preview; vehicles and equipment with maintenance reminders; accounts, roles and permissions; Android companion with offline operation; local backups, verified restoration and disaster recovery; device pairing, sessions, revocation and synchronisation; Windows notifications, the per-user notifier and the in-application notification centre.

**Out of scope in every release:** accounting, invoicing, bookkeeping, payroll, inventory, purchase orders, CRM, HR records, e-commerce, full project management. COMPANY GUARD is not an ERP and must never become one. Any addition needs an owner decision and a new specification revision.

**Deferred to release 1.1:** field-level merge and conflict matrix; cursor change feed with real-time push; interval-based recurrence; recurrence exceptions; in-application Office preview; drag-and-drop calendar rescheduling; per-device quiet-hours profiles; usage-based maintenance; staged rollout channels.

## 3. Repository state

Empty repository: one branch (`main`), one commit (`03bea43`), one file (`README.md`). No code, no tests, no CI, no database, no documentation before this PR. Nothing to reuse, nothing to migrate, nothing to preserve. Full evidence in `docs/REPOSITORY_AUDIT.md`.

## 4. Architecture

| Component | Session | Responsibility | Memory budget |
| --- | --- | --- | --- |
| `CompanyGuard.Service.exe` | Session 0, dedicated service account | Database, scheduler, API, blob store, backup, sync endpoint, audit | under 90 MB idle |
| `CompanyGuard.Desktop.exe` | Interactive user session | WPF interface, calls the API on loopback | under 180 MB working set |
| `CompanyGuard.Notifier.exe` | Interactive user session, one per logged-in user | Renders Windows toasts, routes clicks to the desktop app | under 25 MB |
| `CompanyGuard.Updater.exe` | Elevated, on demand | Staged binary swap, migration, rollback | transient |
| Android application | Device | Local cache, local alarms, outbox | under 120 MB |

Process rules kept unchanged from V1.2 §5.2:

- One service process. The updater runs only during an update. The notifier is one instance per interactive user session, guarded by a single-instance mutex.
- The desktop application never opens the database. It calls the API over HTTPS with the pinned certificate.
- The notifier has no window, no tray icon, and no timer other than a blocking read on a named pipe.
- No component polls. Scheduling is one armed timer; synchronisation is push or backoff; file changes use a debounced watcher.
- The desktop has no offline mode. It is a client only (V1.2 §25, CC-09).

### Directory structure

```
docs/                          these four documents, ADRs, runbook
src/CompanyGuard.Domain/       entities, permission constants, recurrence rules
src/CompanyGuard.Data/         SQLite access, migrations/
src/CompanyGuard.Service/      host, scheduler, api/, blobs/, backup/, pipe/, audit/
src/CompanyGuard.Contracts/    DTOs shared with desktop and contract tests
src/CompanyGuard.Desktop/      views/, viewmodels/, resources/fr/, themes/
src/CompanyGuard.Notifier/     pipe client, toast renderer, click router
src/CompanyGuard.Updater/      staged swap, migrate, roll back
src/CompanyGuard.Installer/    packaging, service registration, logon task
android/                       app/, core/, data/ (Room, Keystore)
tests/unit  tests/integration  tests/perf  tests/contract
```

No web template applies to this project. The workspace is a .NET and Kotlin product, and the available starters are web only. M1 scaffolds with `dotnet new` and the Android Gradle template, not a website starter.

## 5. Storage protection rules (exact, from V1.2 §5.3)

| Path | Content | Protection |
| --- | --- | --- |
| `C:\ProgramData\CompanyGuard\db` | SQLite database, WAL | ACL: service account only |
| `C:\ProgramData\CompanyGuard\blobs` | Encrypted content-addressed blobs | AES-256-GCM, unique nonce |
| `C:\ProgramData\CompanyGuard\pki` | Private CA and server certificate | DPAPI machine scope |
| `C:\ProgramData\CompanyGuard\backups` | Encrypted archives and manifests | DEK plus recovery kit |
| `%LOCALAPPDATA%\CompanyGuard` | Client cache, DPAPI-protected refresh token, logs | User profile |

These five paths, their contents and their protections are fixed. This plan adds no path, relaxes no ACL and moves no key. Uninstall removes the service, the notifier logon task and the AUMID registration, and leaves the data directory unless it is explicitly deleted.

## 6. Loopback and LAN API bindings

| Listener | Address | Clients | Rule |
| --- | --- | --- | --- |
| Loopback | `https://127.0.0.1:<port>` | Desktop application, updater health check, notifier handshake | Certificate pinned. The desktop never opens the database |
| LAN | `https://<LAN address>:<port>`, default **7443** | Android phones | Port configurable. TLS from the private CA |

Rules:

1. The service binds loopback and the LAN interface only. No UPnP, no automatic port forwarding, no inbound internet dependency (V1.2 §14.1, §14.2).
2. One certificate, issued by the private CA, carries both the loopback name and the current LAN address.
3. If the LAN IP changes, the CA re-issues the certificate for the new address. Pinned devices continue to work without re-pairing.
4. Phones pair on the same local network. The QR code carries the server address, the certificate fingerprint and the pairing code. Manual entry of the address is the fallback.
5. Wi-Fi client isolation blocks phone-to-PC traffic. The pairing screen detects an unreachable server and explains the probable cause in French.
6. Remote access stays optional: a WireGuard or Tailscale tunnel operated by the company. CGNAT is a stated limitation — the product never depends on inbound internet access. No built-in relay, no vendor intermediary, no subscription.
7. The installer adds the firewall rule for the single port and removes it on uninstall.
8. Health endpoint answers on loopback only. LAN clients use the versioned API.

## 7. Database schema and migration plan

27 entities from V1.2 §17: User, Role, Permission, RecoveryCode, Device, DeviceSession, PairingKey, AuthEvent, Reminder, ReminderOccurrence, NotificationQueue, NotificationPreference, Task, TaskItem, Contract, Document, DocumentVersion, Blob, Asset, MaintenanceRecord, Tag, EntityTag, AuditEvent, SyncLog, ChangeLog, BackupRecord, AppSetting.

Every syncable table carries: `id` (UUIDv7), `revision`, `updated_at_utc`, `deleted_at`, `origin_device_id`, `change_seq`.

| Migration | Milestone | Content |
| --- | --- | --- |
| `0001_core` | M1 | User, Role, Permission, RecoveryCode, AppSetting, AuditEvent, AuthEvent, BackupRecord, schema version |
| `0002_identity` | M2 | Device, DeviceSession, PairingKey, NotificationQueue, NotificationPreference |
| `0003_schedule` | M3 | Reminder, ReminderOccurrence, unique index on `(occurrence_id, device_id, offset)` |
| `0004_records` | M4 | Contract, Document, DocumentVersion, Blob, Task, TaskItem, Asset, MaintenanceRecord, Tag, EntityTag, ChangeLog, SyncLog, search indexes |
| `0005_hardening` | M5 | Backup metadata completeness, retention fields, any index proven necessary by the performance run |

Rules:

1. Forward-only numbered SQL files. `PRAGMA user_version` is the schema version.
2. Each migration runs in a transaction, after an automatic backup.
3. The service refuses to start if the schema is newer than the binaries (T30).
4. No destructive migration without the owner's written approval.
5. A failed migration leaves the previous binaries able to start, the backup intact, and a clear French message.

## 8. API contract plan

Prefix `/api/v1`. HTTPS with the pinned certificate. Access token 15 minutes in memory; refresh token 30 days, rotating; reuse revokes the device family and writes an audit event.

| Area | Endpoints |
| --- | --- |
| Authentication | `POST /auth/login`, `/auth/refresh`, `/auth/logout`, `/auth/unlock/hello`, `POST /auth/reset-code/use`, `GET /auth/me` |
| Pairing | `POST /pairing/keys`, `POST /pairing/redeem` |
| Devices | `GET /devices`, `DELETE /devices/{id}`, `POST /devices/{id}/wipe` |
| Reminders | `GET/POST/PATCH/DELETE /reminders`, `POST /reminders/{id}/snooze`, `/complete`, `/postpone`, `GET /occurrences` |
| Notifications | `GET /notifications`, `PATCH /notifications/{id}`, `POST /notifications/ack` |
| Calendar | `GET /calendar?from&to&type&assignee` |
| Tasks | `GET/POST/PATCH/DELETE /tasks`, `POST /tasks/{id}/complete`, `POST /tasks/reassign` |
| Contracts | `GET/POST/PATCH/DELETE /contracts`, `POST /contracts/{id}/renew` |
| Documents | `GET/POST/PATCH/DELETE /documents`, `GET /documents/{id}/versions`, `GET /documents/{id}/blob` |
| Assets | `GET/POST/PATCH/DELETE /assets`, `/assets/{id}/maintenance` |
| Search | `GET /search?q` |
| Sync | `GET /sync/pull?since`, `POST /sync/push` |
| Administration | `/admin/users`, `/admin/roles`, `/backup/run`, `/backup/list`, `/backup/restore`, `GET /audit/verify`, `GET /health` |

Rules:

- Every endpoint checks a permission constant on the server. The interface only hides what the user cannot do.
- `Idempotency-Key` on every write, retained server-side for 30 days.
- Blob download and upload stream in 64 KB chunks.
- Error bodies use stable codes and French messages from the resource files.
- Writes to a record with a stale `revision` return 409 with the current record.

## 9. Milestone field structure (count corrected)

V1.2 §18 and §23 fix **eight** fields per milestone. The brief asks for **fifteen**. The plan uses **seventeen**: the eight from V1.2 plus nine from the brief. Two V1.2 fields that the brief omits (exit criteria, and acceptance tests kept separate from unit tests) are restored.

| # | Field | Source |
| --- | --- | --- |
| 1 | Objectives | V1.2 + brief |
| 2 | Required components | V1.2 |
| 3 | Dependencies | V1.2 + brief |
| 4 | Deliverables | V1.2 + brief |
| 5 | Security requirements | V1.2 (brief: security implementation) |
| 6 | Performance requirements | V1.2 (brief: performance validation) |
| 7 | Acceptance tests | V1.2 |
| 8 | Exit criteria | V1.2 |
| 9 | Existing code to reuse | brief |
| 10 | New components required | brief |
| 11 | Project and folder structure | brief |
| 12 | Database changes | brief |
| 13 | API endpoints | brief |
| 14 | UI screens | brief |
| 15 | Tests | brief (unit and integration, separate from acceptance) |
| 16 | Risks | brief |
| 17 | Estimated effort | brief |

## 10. M1 — Foundation (2 weeks)

| Field | Content |
| --- | --- |
| Objectives | A repository that builds, installs and restores. No business feature. |
| Required components | Repository, CI, signed EXE installer, Windows service, private CA, DEK and recovery kit, design tokens, French resources, logging. |
| Dependencies | None. |
| Deliverables | Installer, service, first-run wizard, recovery kit export and verification, token library, empty French shell. |
| Security requirements | Argon2id, DPAPI key storage, fail-closed startup, HTTPS with the private CA, no secret in configuration. |
| Performance requirements | Idle under 90 MB, startup under 70 MB, CPU under 0.5 %, zero idle disk writes, service startup under 3 s. |
| Acceptance tests | T01, T02, T28. |
| Exit criteria | A non-technical user installs on a clean Windows 11 VM, exports and verifies the kit, and the service survives reboot without manual action. |
| Existing code to reuse | None. The existing `README.md` is kept unchanged. |
| New components required | Solution and project skeleton, CI workflow, installer, service host, private CA, DEK and kit, token library, French resource files, logging with Warning default. |
| Project and folder structure | `src/` tree of §4 created. `docs/` already present. `tests/` with one smoke test per project. |
| Database changes | `0001_core`: User, Role, Permission, RecoveryCode, AppSetting, AuditEvent, AuthEvent, BackupRecord. |
| API endpoints | `GET /health`. Authentication scaffolding only. |
| UI screens | Sign-in shell (Figure 1), first-run wizard: welcome, administrator account, kit export and verification, power-plan check. French strings from resources. |
| Tests | Migration apply and rollback test; kit export and verify round trip; nonce count test; installer smoke test on a VM. |
| Risks | Toast APIs on a 4 GB N100 unproven (High) — spike now, before the notifier is built. Installer choice not final (ADR-006). D2 PENDING blocks the kit-skip branch. |
| Estimated effort | 2 weeks. |

## 11. M2 — Accounts, sessions, pairing and notifications (3 weeks)

| Field | Content |
| --- | --- |
| Objectives | Identity, persistent login, device pairing, and the Session 0 notification architecture. |
| Required components | Login, Windows Hello unlock, refresh-token rotation, lock screen, reset code, pairing keys, device list, notifier process, notification queue. |
| Dependencies | M1. |
| Deliverables | Working login, persistent session, pairing under two minutes, toasts with the desktop closed, device management screen. |
| Security requirements | Token reuse detection, attempt and rate limits, hashed pairing codes, audit events for any override. |
| Performance requirements | Notifier under 25 MB, no polling, notification within 60 s of due time. |
| Acceptance tests | T03 to T12, plus the seven notification tests of V1.2 §6.6. |
| Exit criteria | A phone pairs in under two minutes; a toast appears with the window closed; a revoked device is blocked within 15 minutes; no password is requested after a Windows restart. |
| Existing code to reuse | M1 identity scaffolding, token library, logging, audit writer. |
| New components required | Session store, refresh rotation chain, pairing key service, pipe server and pipe client, queue with states pending/delivered/acknowledged/failed, single armed timer, notifier logon task, AUMID registration. |
| Project and folder structure | `src/CompanyGuard.Notifier/` created. `src/CompanyGuard.Service/api/auth`, `api/pairing`, `api/devices`, `pipe/`, `scheduler/`. |
| Database changes | `0002_identity`: Device, DeviceSession, PairingKey, NotificationQueue, NotificationPreference. |
| API endpoints | Authentication, pairing, devices, notifications-ack sections of §8. |
| UI screens | Sign-in (Figure 1), lock screen, pairing with 40 px code and countdown (Figure 5), connected devices (Figure 6), notification centre shell (Figure 3). |
| Tests | Refresh rotation and reuse revocation; five-attempt lockout; pairing expiry and attempt limit; the seven §6.6 notification scenarios as integration tests. |
| Risks | D4 PENDING blocks the whole milestone — resolve before start. D1 PENDING blocks the override branch. D3 PENDING blocks the automatic lock. Notifier suppressed by policy (High). |
| Estimated effort | 3 weeks. Four weeks if D4 is refused and phone work returns at release 1.1. |

## 12. M3 — Reminders, recurrence and calendar (3 weeks)

| Field | Content |
| --- | --- |
| Objectives | The core value of the product. |
| Required components | Reminder lifecycle, recurrence rules, occurrence generation, offsets, snooze, postpone, notification centre, calendar views, Android local alarms. |
| Dependencies | M2. |
| Deliverables | Full reminder CRUD, recurrence engine, occurrence table, calendar, notification centre with grouping and history. |
| Security requirements | Permission checks on every endpoint; occurrence uniqueness enforced by a database constraint. |
| Performance requirements | Dashboard under 800 ms; occurrence generation for 10 000 reminders under 50 ms. |
| Acceptance tests | T13, T14, T27. |
| Exit criteria | A daily reminder produces exactly one notification per day over a week of restarts, including a clock change, with no duplicates and no misses. |
| Existing code to reuse | M2 scheduler, queue, pipe, permissions. |
| New components required | Recurrence expander (none, daily, weekly with chosen weekdays, monthly by day or nth weekday, yearly), occurrence writer, offset planner, snooze and postpone, grouping, calendar view models, Android alarm scheduling. |
| Project and folder structure | `src/CompanyGuard.Domain/Recurrence/`, `src/CompanyGuard.Service/scheduler/`, `src/CompanyGuard.Desktop/views/Calendar`, `android/app/alarm/`. |
| Database changes | `0003_schedule`: Reminder, ReminderOccurrence, unique index on `(occurrence_id, device_id, offset)`, calendar indexes on `due_at_utc`. |
| API endpoints | Reminders, occurrences, notifications, calendar sections of §8. |
| UI screens | Dashboard with four counters (Figure 2), reminder form, notification centre with filters (Figure 3), calendar month (Figure 4) plus week and day views. |
| Tests | Recurrence unit tests per rule type; DST transition test; two timer fires produce one toast; occurrence count and dashboard timing against the full dataset. |
| Risks | DST and month-end edge cases (Medium); weekday-only vs day-of-month ambiguity; occurrence growth over three years (Medium). |
| Estimated effort | 3 weeks. |

## 13. M4 — Contracts, documents, tasks and assets (3 weeks)

| Field | Content |
| --- | --- |
| Objectives | The business records layer. |
| Required components | Contracts with statuses and expiry reminders, encrypted blob store with versions, native preview, tasks, assets and maintenance. |
| Dependencies | M1 and M2; M3 for expiry reminders. |
| Deliverables | Document upload, versioning, preview, archive; contract lifecycle; tasks; asset registry; maintenance schedule. |
| Security requirements | AES-256-GCM chunked encryption, checksum during streaming, upload validation, path traversal prevention. |
| Performance requirements | 200 MB upload raises service memory by under 8 MB; search under 300 ms over 2 000 documents. |
| Acceptance tests | T20, T21, T24, T26. |
| Exit criteria | A contract is uploaded, versioned, previewed, printed; the previous version is still readable; an expiry reminder fires exactly once. |
| Existing code to reuse | M1 storage layout and DEK, M2 audit, M3 reminder offsets for expiry. |
| New components required | Blob writer and reader per ADR-004 and ADR-005, upload validator (extension allowlist, MIME sniff, magic bytes, 200 MB limit, sanitised name), versioning, native preview host, contract lifecycle, task board, asset registry, maintenance records, hash-chained audit verifier. |
| Project and folder structure | `src/CompanyGuard.Service/blobs/`, `api/documents/`, `api/contracts/`, `api/tasks/`, `api/assets/`, `src/CompanyGuard.Desktop/views/Documents`. |
| Database changes | `0004_records`: Contract, Document, DocumentVersion, Blob, Task, TaskItem, Asset, MaintenanceRecord, Tag, EntityTag, ChangeLog, SyncLog, search indexes. |
| API endpoints | Contracts, documents, tasks, assets, search sections of §8. |
| UI screens | Documents list and detail with versions, contract list and detail, task board, asset list and maintenance history, search panel. |
| Tests | Version retention and checksum; 200 MB memory probe; tampered chunk fails; upload rejection suite; Unicode round trip; audit tamper detection. |
| Risks | Preview of Office files depends on the installed application (Medium); large-file memory regression (Medium); D5 PENDING blocks the admin reset of user records, not documents. |
| Estimated effort | 3 weeks. |

## 14. M5 — Android, backup and restoration (3 weeks)

| Field | Content |
| --- | --- |
| Objectives | The mobile companion and the safety net. |
| Required components | Android application with cache and alarms, release 1.0 synchronisation, backup to two destinations, restore drill, disaster runbook. |
| Dependencies | M3 and M4. |
| Deliverables | Android APK, offline cache, outbox, conflict screen, backup engine, restore report, runbook. |
| Security requirements | Keystore-protected tokens, database encryption, revocation handling, no plaintext cache. |
| Performance requirements | Android under 2 % per 24 h; cold start under 2 s; initial sync under 90 s. |
| Acceptance tests | T09, T15 to T19, T22 to T25, T29, T30. |
| Exit criteria | Restore on a different physical PC reproduces all data; a revoked phone cannot read new data; the phone rings with the server off; every acceptance test recorded. |
| Existing code to reuse | M2 pairing and tokens, M3 occurrences and alarms, M4 metadata and blobs. |
| New components required | Compose app with four destinations, Room cache, Keystore-wrapped device key, outbox worker, pull and push client, conflict screen, exact-alarm scheduler, boot receiver, backup engine with two destinations, restore report, one-page runbook. |
| Project and folder structure | `android/app/`, `android/data/`, `android/core/`; `src/CompanyGuard.Service/backup/`; `docs/runbook/`. |
| Database changes | `0005_hardening`: backup retention fields, any index the performance run proves necessary. |
| API endpoints | Sync pull and push, device wipe, backup run/list/restore sections of §8. |
| UI screens | Android home (Figure 7), Android pairing (Figure 8), agenda, alerts, settings, conflict screen, offline banner. Desktop backup and restore screens. |
| Tests | Offline creation and sync; conflict 409; tombstone wins; restore drill; disk at 95 %; battery over 48 h; failed migration; revoked device blocked. |
| Risks | **D7 PENDING blocks the M5 scope and the release 1.0 end date.** Restore on different hardware needs a second physical PC (High, logistics). OEM alarm killers (High). Lost kit during restore (Critical). |
| Estimated effort | 3 weeks. Release 1.0 total 14 weeks. |

## 15. Release 1.1 — Advanced synchronisation (4 weeks)

| Field | Content |
| --- | --- |
| Objectives | Field-level merge and real-time change propagation. |
| Required components | Cursor change feed, SignalR push, field-level merge matrix, conflict resolution interface, staged rollout channels. |
| Dependencies | All M5 exit criteria passed, and all release 1.0 acceptance tests recorded as passed. |
| Deliverables | Change feed, merge engine, conflict interface, update channels. |
| Security requirements | Conflict records preserved for audit; permission reduction handled explicitly. |
| Performance requirements | Sync of 1 000 changes under 5 s; no regression in idle metrics. |
| Acceptance tests | Offline reconciliation, delete-versus-edit, permission reduction, sibling document versions. |
| Exit criteria | Two devices editing the same record offline converge without data loss, and every conflict is explainable in the audit trail. |
| Existing code to reuse | M5 sync endpoint, ChangeLog, outbox, conflict screen. |
| New components required | Cursor feed with monotonic `change_seq`, SignalR hub (justified only here), merge matrix, conflict UI, staged channels. |
| Project and folder structure | `src/CompanyGuard.Service/sync/feed/`, `sync/merge/`, `src/CompanyGuard.Desktop/views/Conflicts`. |
| Database changes | Field-level change rows; conflict record table. Design begins only after M5. |
| API endpoints | `GET /sync/feed?cursor`, SignalR hub endpoint. |
| UI screens | Conflict resolution screen replacing the keep-mine/use-server pair. |
| Tests | Two-device convergence; delete versus edit; permission reduction; sibling versions. |
| Risks | **D7 PENDING decides whether this is release 1.1 or part of release 1.0.** Merge complexity is the main schedule risk. |
| Estimated effort | 4 weeks. |

## 16. Dependency graph

```
M1 ──► M2 ──► M3 ──► M5 ──► Release 1.1
        └────► M4 ──┘
```

- M2 needs M1. M3 needs M2. M5 needs M3 and M4.
- M4 needs M1 and M2; it uses M3 only for expiry reminders, so M4 can start one week before M3 closes if the owner accepts the overlap risk.
- Release 1.1 needs every M5 exit criterion and every release 1.0 acceptance test.
- D4 gates the M2 start. D7 gates the M5 scope and the release 1.0 end date. D6 gates palette selection only.

## 17. Release 1.0 synchronisation (complete behaviour)

Release 1.0 does not merge concurrent edits. It guarantees that no write is lost silently, that offline work is always accepted, and that the user is told when a conflict occurred. This is a deliberate, documented limitation.

**Data on the device**

| Table | Content | Retention |
| --- | --- | --- |
| `reminder` | Full metadata for permitted records | All |
| `occurrence` | Concrete due dates | Rolling 60-day window |
| `task` | Assigned or shared tasks | All open, 90 days closed |
| `contract` | Metadata only | All |
| `document_meta` | Name, size, checksum, version | All |
| `document_blob` | Downloaded files | On demand, 50 MB LRU cache |
| `outbox` | Pending operations | Until acknowledged |
| `sync_state` | `last_pulled_seq`, `last_sync_at`, `schema_version` | Single row |

**Initial synchronisation.** Reference data first (users, roles, settings), then records in pages of 500 ordered by `change_seq`. `last_pulled_seq` is stored only after a page is committed, so an interrupted sync resumes without gaps. Document binaries are not downloaded, only metadata; a binary is fetched when opened. The occurrence table is filled 60 days ahead in the same pass. Target: under 90 seconds on LAN with progress and cancel.

**Offline creation and editing.** Records created offline get a UUIDv7 generated on the device, identical in form to a server id — no temporary identifiers, no id rewriting. The record is written locally with `sync_state = pending_create` and an outbox row. An edit stores `base_revision`, the revision the user saw. Unsynced records carry a grey dot and the label “Non synchronisé”. Deleting a never-synchronised record removes it locally and deletes its outbox row with no server call.

**Outbox.** Fields: `id, entity_type, entity_id, operation, payload_json, base_revision, idempotency_key, attempts, next_attempt_at, status`. FIFO globally with strict per-entity ordering. Idempotency key is a UUIDv7 generated at enqueue and retained server-side for 30 days. Up to 100 operations per request. Acknowledged: the server returns `revision` and `change_seq`, the device stores them and deletes the row. Rejected: 409 with the current record; the operation moves to conflict. Forbidden: 403 when permissions changed; the operation is discarded and the user is told in French.

**Retry and interruption.** Backoff 2 s, 5 s, 15 s, 60 s, 5 min, 15 min, then hourly; never faster than 2 s. Connectivity is inferred from the request result, not a permanent network monitor. A network failure never deletes an outbox row and never marks a record permanently failed. After five failed attempts the item is flagged “en attente de réseau” and can be retried manually. Airplane mode, Wi-Fi change and captive portals are handled identically: the request fails and backoff continues.

**Pull and conflicts.** On every successful connection the device pulls changes since `last_pulled_seq` before pushing. Server ordering is the only clock; device clocks are for display only. If `base_revision` is older than the server revision and the record changed on the server, the server refuses with 409 and returns the current version. The device shows the conflict screen “Cette fiche a été modifiée sur un autre appareil”, with both versions and two actions: keep mine (re-push with the current revision) or use the server version. No field-level merge exists. Both versions are recorded in the audit trail. Tombstones always win over edits: the record stays deleted and the local edit is stored as a conflict note, so nothing disappears silently.

**Situations**

| Situation | Behaviour |
| --- | --- |
| Two phones, different records | No conflict, normal operation |
| Two phones, same record, both online | First push succeeds, second receives 409 and shows the conflict screen |
| One phone offline for a week | Pulls first, detects every server change, presents conflicts one at a time |
| Server switched off | Cached data readable, alarms fire, outbox accumulates, grey banner “Serveur injoignable” |
| Reminder due while offline | Fires from the local occurrence table; no server contact |
| No sync for 45 days | Warning that future reminders may be incomplete |
| Server returns | Pull, then push, then conflict resolution |

**Limits stated to the user:** no automatic merge, no real-time propagation between devices, no background sync more often than every 15 minutes, tombstone-wins deletion. All are removed or reduced in release 1.1.

## 18. Encryption, nonce uniqueness and recovery guarantees

**Key hierarchy (V1.2 §9.1)**

| Key | Location | Purpose |
| --- | --- | --- |
| DEK, 256-bit | DPAPI machine scope; a wrapped copy per device | Encrypts blobs and backups |
| Device key pair | Android Keystore | Device authentication and DEK unwrap |
| TLS server key | Private CA folder, DPAPI | HTTPS on the local network |
| Update signing key | Owner-held offline key | Signs manifests and packages |

**Nonce uniqueness.** V1.2 fixes the rule — AES-256-GCM with a unique nonce — but not the mechanism. ADR-005 decides it: a 96-bit nonce built from a 32-bit random prefix per encryption plus a 64-bit chunk counter, with the prefix stored in the blob header. The counter never repeats within an encryption. If it would overflow, the write fails closed and requests a new key version. Random-only nonces are not used, because hundreds of thousands of chunks under one key carry a real collision risk. The chunk index and blob id are authenticated as associated data, so chunks cannot be reordered or substituted. After a restore or a key rotation the DEK version changes, so an old nonce never meets a new key. Two tests enforce this: distinct-nonce count over a 200 MB encryption, and tampered-chunk failure.

**Recovery guarantees (V1.2 §9)**

| Mechanism | Protects | Recovers | Cannot do |
| --- | --- | --- | --- |
| Account password | Application access | Nothing; it is only an authentication factor | Decrypt documents |
| Reset code (12 words, first run) | Account access | A forgotten password, offline | Decrypt data if the key is lost |
| Recovery kit file | The encryption key (DEK) | Decryption on any machine | Recover data never backed up |
| Token revocation | Active sessions | Stops a device | Erase downloaded data |
| Backup archive | The workspace | Everything on replacement hardware, with the kit | Restore anything if the kit is lost |

**Outcome matrix (V1.2 §9.3), summarised:**

- Password forgotten with the reset code: recovered, no loss.
- Password and code lost, another administrator exists: reset by that administrator, no loss, audit entry.
- Password, code and the only administrator lost: access denied, data unreachable on disk, recoverable only by restoring on a new PC with the kit, then creating a new owner.
- Kit lost, PC and password intact: normal operation, but a hardware failure becomes fatal. The application warns until a new kit is exported.
- **Kit lost and the PC fails: permanent loss. This is the single irreversible scenario.**
- PC stolen, kit stored separately: protected, recoverable with backup plus kit.
- PC stolen, kit stored on the same PC: **exposed unless BitLocker is enabled.** BitLocker is strongly recommended at first run.

**Restore on replacement hardware.** Install and stop at the first-run screen. Choose “Restore an existing workspace”. Select the latest backup and enter the recovery kit. The service verifies the manifest, checks the schema, restores database and blobs, and verifies row counts and checksums. A new private CA is generated, because the old certificate was bound to the previous machine. Phones must be re-paired. A post-restore report lists documents, contracts, reminders and any checksum mismatch. This procedure must run on a different physical computer before release 1.0 is complete.

**Revocation limits.** Revocation deletes the wrapped key, revokes all sessions and blocks future requests. It takes effect within 15 minutes for access tokens and immediately for refresh. It cannot erase data already downloaded to the device. Four compensating controls apply: encrypted local database with a Keystore key, unlock required after 15 minutes in the background, remote wipe queued at next connection on a best-effort basis, and password change by the administrator. Guidance for a stolen phone: revoke immediately and treat synchronised documents as disclosed.

## 19. Windows desktop plan

- WPF, MVVM per ADR-002. No database access, API over loopback only.
- 236 px sidebar in `brand.900`, 72 px top bar, content on `surface.base`. Sidebar collapses to a 64 px rail between 900 and 1100 px, becomes a drawer below 900 px.
- Sidebar order: Tableau de bord, Échéances, Calendrier, Tâches, Documents, Contrats, Véhicules, Maintenance, then Utilisateurs, Appareils, Paramètres.
- Top bar holds search, notification bell with unread count, sync indicator and avatar. The bell opens a right-side panel, not a page.
- Keyboard: Ctrl+K search, Ctrl+N new, Ctrl+L lock, F5 refresh.
- Lists virtualise. No blur, acrylic, Mica or large shadows. Animations are opacity and transform only, 120–220 ms, disabled under reduced motion.
- Every string from a resource file. Arabic resources prepared and disabled.

## 20. Windows service and notifier plan

- One service, automatic delayed start, dedicated service account, least privilege.
- Startup: open the database, recompute missed occurrences, re-arm the single timer, start the API.
- Missed items older than 24 hours are summarised once, never replayed individually.
- Shutdown flushes the queue, records the last sequence and exits. Pending occurrences survive in the database.
- Service crash: Windows recovery restarts it; occurrences between crash and restart are delivered once, deduplicated by the unique constraint.
- Notifier: one per session, single-instance mutex, no window, no tray icon, blocking pipe read, zero idle CPU. Crash recovery by the logon task, or by the desktop application on launch.
- If no notifier is connected for more than two minutes, the service logs a warning and the queue accumulates without loss.
- At logoff the notifier exits cleanly. Notifications generated while nobody is logged in are delivered as one summary at the next logon.
- Notification levels: Critique (danger red, distinct sound once, bypasses quiet hours, pinned), Importante (amber, soft chime), Normale (blue, silent by default, batched above five per hour).
- Quiet hours default 21:00–07:00, bypassed by Critique.

## 21. Android application plan

- Kotlin, Jetpack Compose, minimum supported Android version fixed at M5 kickoff. Room cache, Keystore-wrapped device key.
- Bottom navigation with four destinations only: Accueil, Agenda, Alertes, Réglages. Cards 76 px, coloured left edge for priority.
- Pull-to-refresh on every list. Floating action button for the primary action.
- Offline is the expected state: a discreet grey bar with a timestamp, never a blocking dialog.
- No permanent foreground service and no persistent socket.
- **Exact-alarm permission:**
  1. The manifest declares the exact-alarm permission.
  2. The app requests it at the moment it is needed, with a French explanation of what breaks without it.
  3. Granted: alarms are scheduled exactly, allowed while idle, for every occurrence inside the 60-day window.
  4. Refused: honest degraded mode. Alarms fall back to inexact scheduling, a visible banner says reminders may be late, and the settings screen offers to grant the permission. No silent failure.
  5. A boot receiver re-arms alarms after reboot, app update and time-zone change.
  6. OEM alarm killers are covered by vendor guidance in the help screen and by a recorded test on the target device. The risk stays High.
- Battery budget: under 2 % per 24 hours over 48 hours with 20 alarms and 4 sync cycles, screen off, measured with `dumpsys batterystats`.
- APK signature v2/v3, monotonic versionCode, documented sideload screens.

## 22. Pending owner decisions and their gates

All seven stay **PENDING**. No implementation task treats any of them as approved. For each, both branches exist in the plan and the code path is marked `[PENDING Dx]`.

| ID | Decision | Gate point | Tasks that depend on it | If not approved |
| --- | --- | --- | --- | --- |
| D1 | Administrator may bind a pairing key to another user | M2 pairing slice | Pairing key target field, confirmation naming the target, audit event with both identities, phone confirmation screen, T08 | Pairing binds only to the signed-in account |
| D2 | Recovery kit export mandatory, no skip | M1 first-run wizard | Wizard step 3, verification gate, permanent red warning state | A skip option exists with a permanent red warning |
| D3 | Automatic lock after 10 minutes | M2 session slice | Idle watcher, lock screen, policy setting | Lock stays manual (Ctrl+L only) |
| D4 | Authentication and pairing included in release 1.0 | **Before M2 starts** | All of M2, the release 1.0 scope, the phone schedule | Authentication and pairing move to release 1.1; 1.0 ships without phones |
| D5 | Administrator can reset an employee password without the old one | M2 user administration slice | Reset endpoint, audit entry, notification to the employee | Reset requires the employee's own reset code |
| D6 | Bleu Gardien as the official identity | Before any theme file is written | Palette selection only | Alternative palette adopted. Token structure and roles unaffected |
| D7 | Advanced synchronisation deferred to release 1.1 | **Before M5 scope is fixed** | M5 scope, release 1.0 end date, release 1.1 content | Release 1.0 delivery extends by four weeks |

**Conditional schedule.** M2 starts only after D4. The release 1.0 end date is fixed only after D7. Until then the plan shows both branches and no date is promised.

## 23. Git branching and commit strategy

Rules:

1. Never commit to `main`. Never merge into `main`. Never delete a branch. Never force-push. Never rewrite history. Never delete project data.
2. Work happens on `feature/company-guard-v1`, created from `main` at `03bea43`.
3. One pull request per milestone slice, for example `M2: pairing`.
4. Language of commits and PR titles: English, one line, imperative mood, with the milestone in the prefix (`M1:`, `M2:`).
5. No commit mixes a refactor with a feature. No generated binary in the repository.
6. A documentation change is a documentation PR. Application code and documentation never share a commit.
7. The owner merges. The agent never merges.
8. `main` should get a ruleset after this PR: require a pull request, block force-push, block deletion.

## 24. Performance plan

**Dataset (V1.2 §7.4), mandatory:** 3 users, 4 devices, 10 000 reminders over three years, 2 000 documents averaging 400 KB, 500 contracts, 120 vehicles, 50 000 audit rows. A product measured on an empty database has proven nothing.

**Budgets (V1.2 §7.2), targets not results**

| Metric | Target | Condition |
| --- | --- | --- |
| Service idle RAM | under 90 MB private working set | 24 h after start, no client |
| Service RAM after startup | under 70 MB | 60 s after start |
| Service RAM under load | under 150 MB | 10 000 reminders, 2 000 documents, 20 devices, one hour |
| Service idle CPU | under 0.5 % average | 24 h observation |
| Service CPU during sync | under 12 % average | 1 000-change synchronisation |
| Idle disk writes | 0 bytes per hour, excluding the 5-minute heartbeat | 1 h with no user activity |
| Dashboard load | under 800 ms | 10 000 reminders, 2 000 documents, cold cache |
| Desktop startup | under 1 s to first window, under 4 s to interactive | 10 runs, median |
| Service startup | under 3 s to first health response | After reboot |
| Notification reliability | 99.9 % within 60 s of due time, zero duplicates | 500 seeded occurrences over 48 h |
| Android battery | under 2 % per 24 h | 20 alarms, 4 sync cycles, screen off, 48 h |
| Android cold start | under 2 s | 2020 mid-range device |

**Protocol (V1.2 §7.3), nine steps**

1. Use a physical N100-class machine with 4 GB RAM and an SSD. Virtual machine figures are not accepted at a gate.
2. Record the private working set every 5 minutes for 24 hours. A positive slope above 1 MB per hour indicates a leak and blocks the gate.
3. Measure CPU with Performance Monitor on the service process instance, averaged over the window.
4. Measure startup from process creation to the first rendered frame, and separately to the moment data appears.
5. Measure the dashboard with the full dataset, cold start, three runs, median.
6. Measure notification reliability by reconciling the occurrence table with the delivery queue, counting duplicates explicitly.
7. Measure Android battery with `dumpsys batterystats` over 48 hours, screen off, default settings, no charger.
8. Write every measurement into the traceability matrix with machine model, Windows build, dataset version and date. A budget without a recorded run is unverified.
9. A regression above 15 % against the previous milestone blocks the gate until explained in writing.

**Lightweight rules applied product-wide:** no WebView, no Electron, no embedded browser; virtualised lists; no blur, acrylic or Mica; animations 120–220 ms, opacity and transform only; no permanent Android foreground service or persistent socket; logging defaults to Warning, Information only for 30 timed minutes from diagnostics; document content streams in 64 KB chunks.

## 25. Testing strategy

| Layer | Tool | Scope |
| --- | --- | --- |
| Unit | xUnit | Recurrence rules, nonce construction, offsets, permissions, validation, migration parsing |
| Integration | `WebApplicationFactory` plus a temporary SQLite file | Endpoints, permissions, token rotation, pairing, sync 409, queue states |
| Contract | Shared DTO project | Desktop and Android agree with the server contract |
| Notification | Integration plus a pipe harness | The seven scenarios of V1.2 §6.6 |
| Performance | Harness on the mandatory dataset | Memory slope, CPU, dashboard, upload growth, sync time |
| Android | Instrumentation on a real device | Alarms after reboot, Doze, Keystore, cold start, battery |
| Acceptance | Manual, recorded | The 30 tests of V1.2 §19, each with machine, build, dataset version and date |
| Disaster | Manual, recorded | Restore on a different physical PC, monthly restore drill |

A test is never marked passed on an assumption. Nine acceptance tests need a stopwatch or a process monitor. Four need a second physical machine or a phone. Both requirements are stated before the milestone starts.

## 26. Risk register

| Risk | Severity | Mitigation |
| --- | --- | --- |
| **PC stolen without BitLocker** | **Critical** | Blobs and database encrypted; BitLocker strongly recommended at first run; kit stored off the machine; exposure stated in the runbook; T22 |
| PC stolen with the kit on the same PC | Critical | Kit custody rule — outside the server PC, for example a safe or with the accountant; monthly confirmation reminder |
| Recovery kit lost and the PC fails | Critical | Mandatory verified export, monthly confirmation, T22 — the single irreversible scenario |
| Update signing key compromise | Critical | Offline key, hardware token, written rotation procedure before the first release |
| Nonce reuse | Critical, unlikely | Counter-based nonce per ADR-005, fail-closed at exhaustion, two dedicated tests |
| Notifier not running after a policy change | High | Logon task, desktop fallback, T10 and T11 |
| Android OEM kills alarms | High | Exact-alarm request, honest degraded mode, vendor guidance, T29 |
| Toast and Windows App SDK behaviour on a 4 GB N100 unproven | High | M1 spike on real hardware before the notifier is built |
| Restore test needs a second physical PC | High | Schedule the machine before M5; the gate cannot pass without it |
| Scope creep toward ERP | High | Closed scope list, change control, owner decision and a new specification revision for any addition |
| Conflict screens confuse users | Medium | Accepted in release 1.0; merge in release 1.1 |
| Performance missed on real N100 hardware | Medium | Measured at M1; targets renegotiated with the owner, never silently relaxed |
| French-only blocks future markets | Medium | Strings externalised from commit one; Arabic resources prepared and disabled |
| Power cut during a write | Medium | WAL and backups; UPS recommended |
| DST and month-end recurrence edge cases | Medium | Dedicated T14 test and unit tests per rule type |
| Two pending decisions block dates | Medium | D4 before M2, D7 before M5 scope; both branches planned |

## 27. Effort and schedule

| Milestone | Effort | Gate |
| --- | --- | --- |
| M1 Foundation | 2 weeks | T01, T02, T28 |
| M2 Identity and notifications | 3 weeks (4 if D4 refused) | T03–T12, §6.6 |
| M3 Reminders and calendar | 3 weeks | T13, T14, T27 |
| M4 Records | 3 weeks | T20, T21, T24, T26 |
| M5 Android, backup and restore | 3 weeks | T09, T15–T19, T22–T25, T29, T30 |
| **Release 1.0** | **14 weeks** | All 30 acceptance tests recorded |
| Release 1.1 advanced sync | 4 weeks | Convergence and audit explainability |

The 14 weeks assume D4 approved and D7 approved. If D4 is refused, the phone work moves out and the 1.0 date changes. If D7 is refused, four weeks are added to release 1.0.

## 28. Definition of done for this planning phase

- Four documents exist: audit, plan, decisions, traceability.
- No application source, no schema, no installer, no workflow.
- `main` untouched. One documentation-only pull request open and unmerged.
- D1–D7 still PENDING.
- Owner approval of the plan is the gate to start M1.
