# COMPANY GUARD — COMPLETE GAP AUDIT

Status: `PARTIAL — audit complete; implementation prioritized below`.
Base used for this audit: remote `feature/company-guard-v1-final-release` tip `280835e`, which is the
current shipped V1 code path behind `main` + tag `v1` (`b551801`).

This audit is written from the actual repository, not from placeholders. Several items that a
superficial check could flag as missing are already implemented in the final-release branch. Each item
below states what exists and what is still missing so the owner can decide without guessing.

## How to read this document

- **Exists** = verified in source.
- **Missing / incomplete** = real gap relative to the production-readiness request.
- **Severity** = Critical, High, Medium, Low.
- **Status** on the right of each fix = not started unless I have already implemented it here.

---

## 1. Data integrity and database

### 1.1 Identity, sessions, pairing, and device revocation schema

- **Exists**
  - `src/CompanyGuard.Data/Migrations/0001_core.sql` through `0008_sync_sequence.sql`.
  - Core tables: `app_user`, `role`, `permission`, `role_permission`, `device`, `device_session`,
    `pairing_key`, `device_revocation`, `notification_queue`, `audit_event`, `auth_event`,
    `backup_record`, `change_log`, `tombstone`, `sync_watermark`, `sync_entity_revision`,
    `sync_sequence`, `recovery_code`, `app_setting`.
  - FK constraints exist in the migration files and foreign keys are enabled via
    `PRAGMA foreign_keys = ON` in `MigrationRunner.cs`.
  - `audit_event` is append-only through two triggers
    (`trg_audit_event_no_update`, `trg_audit_event_no_delete`) in `0001_core.sql`.
- **Missing / incomplete**
  - No dedicated **employees** table exists; users are the only identity records.
  - No explicit referential integrity for "what happens to a user's records when the user is deleted"
    beyond `ON DELETE CASCADE` on some device/pairing rows. Business records are soft-deleted, so this
    is mostly handled, but there is no documented owner-transfer rule when an administrator removes an
    active user.
  - No database corruption detection beyond SQLite's own integrity; there is no periodic `PRAGMA
    integrity_check` scheduled in the service.
- **Why it matters**
  - Soft-deleted business records are recoverable from trash, but deleted users can leave orphaned
    ownership semantics if a company removes a collaborator and later restores data.
  - Corruption detection is cheap and useful for a local-only Windows database.
- **Severity**
  - User/deletion semantics: **Medium**.
  - Corruption detection: **Low** for V1.0, because the database is local and backups exist.
- **Proposed solution**
  - Document that removing an active user is an administrator operation with explicit owner-transfer
    guidance rather than silent cascading deletion of business records.
  - Add a scheduled or on-start lightweight integrity check for the Windows database and log the result
    to the audit trail.
- **Tests required**
  - Attempt to delete an active user with records; verify the expected behavior and error/warning.
  - Corrupt a copy of the database and verify detection/reporting path.
- **Status**
  - Not implemented here yet.

### 1.2 Transactions, change sequencing, idempotency, and tombstones

- **Exists**
  - `sync_sequence` serializes `change_seq` allocation.
  - `change_log` carries `idempotency_key` with a partial unique index
    (`ux_change_log_idempotency_key`).
  - `tombstone` table supports deleted-entity sync.
  - `sync_entity_revision` supports per-entity conflict detection.
  - Sync push is transaction-per-operation and bails on SQLite exceptions.
- **Missing / incomplete**
  - The desktop online record endpoints write directly to business tables and bump their own revision,
    but not every write path goes through the same conflict-aware revision table in exactly the same way
    as sync pushes. The result is mostly fine for single-device Windows use, but the guarantees are not
    perfectly uniform across online and sync writes.
- **Why it matters**
  - If a future multi-device Windows writer appears, mixed revision handling can hide conflicts.
- **Severity**
  - **Low** for current single-desktop service; **Medium** if multi-writer desktop scenarios are added.
- **Proposed solution**
  - Keep the current design for V1.0, but document which writes bump `sync_entity_revision` and which
    only bump the business table revision, and make them uniform before adding more writers.
- **Tests required**
  - Verify revision is bumped on create/update/delete/complete/renew/snooze through both online and sync
    paths.
- **Status**
  - Not implemented here yet.

### 1.3 Backup and restore data consistency

- **Exists**
  - `BackupEndpoints.cs` does a SQLite `BackupDatabase` snapshot into a temp file, zips it with blobs,
    optionally encrypts the zip with a passphrase, stores a SHA-256 and size, and auto-prunes by
    `retention_class`.
  - Restore prepares an extracted copy rather than overwriting in place.
- **Missing / incomplete**
  - The restore endpoint prepares the restored files but does not apply them to the live database in the
    same call. That is a deliberate safety choice, but the exact operator steps to complete the restore
    are not fully encoded as an automated, reversible workflow.
  - Retention policy is per-destination and simple: 30 daily + 12 monthly. There is no separate
    off-site copy automation beyond the `secondary` destination folder.
- **Why it matters**
  - A restore that only "prepares" files can still be misunderstood by an operator who expects a single
    click to replace production data.
- **Severity**
  - **Medium**.
- **Proposed solution**
  - Keep the prepare-then-replace model but document the exact operator steps and a verification step
    before replacing the live database.
  - Keep retention simple for V1.0 and document what "secondary" means in a local company context.
- **Tests required**
  - Backup, restore to a temp location, open the restored database, verify record counts and blobs.
- **Status**
  - Not implemented here yet.

---

## 2. User and permission management

### 2.1 Roles and permissions

- **Exists**
  - Four built-in roles: `administrator`, `manager`, `staff`, `read_only`.
  - Permission catalog seeded from code in `CatalogSeeder.cs` from `Permissions.All`.
  - Role permissions defined in `Roles.cs`.
  - Backend enforces permissions in `RecordEndpoints`, `ReminderEndpoints`, `SyncEndpoints`,
    `BackupEndpoints`, `PairingEndpoints`, and `NotificationEndpoints`.
- **Missing / incomplete**
  - There is no administrator UI for managing users, roles, or device approvals in the desktop app.
    Identity management is currently accessible only through the service's bootstrap/setup path or
    direct database/service operations.
  - No UI or API workflow for password reset or account recovery in the production app path; recovery
    codes exist in the schema but the full recovery workflow is not surface-complete in V1.0.
  - No runtime UI indication of which permission denied a given action beyond generic "Permission
    refusée".
- **Why it matters**
  - A real company needs to create staff accounts, deactivate them, and revoke phones from the
    application, not only from a database file.
- **Severity**
  - **High** for production use; the service can run, but the daily administration story is incomplete.
- **Proposed solution**
  - Add a minimal administration view in the Windows desktop app for users, devices, and pairing, with
    the same backend permission checks already present.
  - Complete the recovery-code workflow or document it as a V1.1 item with owner approval.
- **Tests required**
  - Administrators can create/deactivate a user; non-administrators cannot.
  - Device pairing, listing, and revocation work per permission.
- **Status**
  - Not implemented here yet.

### 2.2 Session and device lifecycle

- **Exists**
  - 15-minute access tokens, 30-day refresh tokens, token family rotation, reuse detection,
    device-scoped revocation, and a persistent Android session with refresh.
  - Pairing keys are one-time, short-lived, hashed, attempt-count limited, and redeemed by the target
    user.
  - Device revocation is recorded in `device_revocation` and enforced in sync.
- **Missing / incomplete**
  - Android login currently still requires the user to enter the server endpoint and optionally a
    certificate pin before logging in, and that endpoint is persisted. The pairing-key-only first-run
    flow requested in the project rules is not the current login screen flow.
  - No explicit session-revocation broadcast to already-connected Android clients; revocation hits sync
    and token validation, but a logged-in phone may keep a valid token until refresh or next sync.
- **Why it matters**
  - The project states Android first-time setup must require only the temporary pairing key, with no
    manual IP/URL/port/hostname entry.
  - Fast revocation feedback matters for lost or stolen phones.
- **Severity**
  - Android first-run flow: **Critical**.
  - Revocation feedback latency: **Medium**.
- **Proposed solution**
  - Implement pairing-key-first Android onboarding: the phone receives the server endpoint and TLS pin
    through the pairing exchange, not through manual typing.
  - Keep existing revocation but consider a small “server says your session is no longer valid” path for
    already-authenticated phones.
- **Tests required**
  - Pair a fresh phone with only the code; verify no manual server address entry is required.
  - Verify invalid/expired/used codes are rejected correctly.
  - Verify revocation stops further sync and eventually ends the session.
- **Status**
  - Not implemented here yet.

---

## 3. Audit history and accountability

### 3.1 Activity history

- **Exists**
  - `audit_event` and `auth_event` tables exist.
  - `audit_event` is append-only via triggers.
  - Some operations already insert audit rows, for example document restore and backup restore
    preparation.
- **Missing / incomplete**
  - Audit coverage is uneven. Many important events still do not write audit rows, including most
    record creates/updates/deletes, login/logout, pairing, device revocation, reminder changes, task
    changes, contract changes, and failed authentication attempts.
  - There is no consolidated read UI for the audit log in the application.
- **Why it matters**
  - Accountability requires a reliable, reviewable trail of who did what and when.
- **Severity**
  - **High**.
- **Proposed solution**
  - Add audit writes to the major write paths through a small helper, keeping audit inserts append-only
    and non-blocking for business operations.
  - Add an administrator audit viewer in the desktop app.
  - Keep the existing append-only trigger protection.
- **Tests required**
  - Perform a sequence of operations and verify relevant audit rows exist with actor, action, entity,
    and timestamp.
  - Confirm ordinary users cannot modify or delete audit rows.
- **Status**
  - Not implemented here yet.

---

## 4. Business workflow completeness

### 4.1 Record lifecycle coverage

- **Exists**
  - Reminders, tasks, contracts, documents, assets, and maintenance records exist with create/read/
    update/delete/complete/renew/snooze flows on the backend.
  - Documents support versions, upload, download, trash, and restore.
  - Sync supports offline creation for reminders, tasks, contracts, documents, and assets on Android.
- **Missing / incomplete**
  - Employees are not a first-class module; the company cannot maintain a staff roster, employment
    fields, or assign work to employees distinct from application users.
  - Vehicles/machines/equipment are represented only as generic assets; there are no richer vehicle
    fields such as registration, VIN, license-plate-style identifier, inspection date, or insured status.
  - Maintenance exists as a child of assets, but there is no dedicated equipment lifecycle beyond that.
  - Inventory/stock and supplier management are out of V1 approved scope and should stay deferred.
  - Android V1 record screens exist but are minimal; they do not yet expose every online detail, filter,
    or edit path.
- **Why it matters**
  - The company asked for richer vehicle fields, employee management, and maintenance in V1.
  - Generic assets are not enough for a fleet or equipment-intensive company.
- **Severity**
  - Employee management: **High** if it is to be in V1.
  - Richer vehicle fields: **High** for a fleet context.
  - Inventory/supplier: **Low as a gap** because it is deferred by agreement; do not implement until
    approved.
- **Proposed solution**
  - Add the approved V1 modules with database, API, desktop, Android, validation, and tests.
  - Defer inventory/supplier until the owner approves that scope.
- **Tests required**
  - CRUD for each new entity, ownership checks, sync push, offline creation, and conflict behavior.
- **Status**
  - Not implemented here yet.

### 4.2 Contract workflow specifics

- **Exists**
  - Contracts can be created, read, updated, deleted, renewed, and synchronized.
  - `renew` extends `end_date_utc` by one year and sets status to `active`.
- **Missing / incomplete**
  - There is no status workflow beyond `draft` and `active` in the running code paths I inspected;
    there is no `expired`, `terminated`, or `closed` lifecycle enforced by the application.
  - No automatic expiration handling while the server is offline; a contract can expire on calendar time
    but the app does not appear to transition it automatically in that scenario.
- **Why it matters**
  - Contracts that expire silently can mislead the company.
- **Severity**
  - **Medium**.
- **Proposed solution**
  - Add a small set of documented contract statuses and transition rules, and decide whether expiration
    is computed on read or written as an event. Keep it simple for V1.
- **Tests required**
  - Create a contract with a past end date and verify the application’s behavior and any status logic.
- **Status**
  - Not implemented here yet.

---

## 5. Dates, recurrence, and time zones

### 5.1 Date/time handling

- **Exists**
  - Server uses `DateTimeOffset` and ISO-8601 (`"O"`) formatting.
  - Recurrence rules exist for reminders, including yearly and nth-weekday styles.
  - Android reminder payloads use UTC strings.
- **Missing / incomplete**
  - No explicit historical review of daylight-saving behavior for local-time displays on Windows or
    Android; the storage is UTC but UI display may compose local time in ad hoc ways.
  - No documented behavior for past-due reminder creation, leap-year recurrence edge cases, or
    month-end/year-end recurrence oddities.
- **Why it matters**
  - Incorrect local-time rendering can confuse users; recurrence bugs can cause missed or duplicated
    reminders.
- **Severity**
  - **Medium**.
- **Proposed solution**
  - Keep UTC storage, but audit every place local time is rendered and make formatting consistent.
  - Add tests for recurrence edge cases and past-due creation.
- **Tests required**
  - Recurrence across DST transition, leap year, end-of-month, and past-due reminder creation.
- **Status**
  - Not implemented here yet.

---

## 6. Notifications and reminders

### 6.1 Local and server notifications

- **Exists**
  - Windows notification pipe with DACLs and identity checks.
  - Android notification worker and local delivery marker to reduce duplicates.
  - Idempotent reminder notification handling on Android.
- **Missing / incomplete**
  - Notification reliability across phone restart, app update, and long offline periods is not fully
    proven for every scenario in automated tests accessible here.
  - There is no end-to-end notification test that proves a reminder fired after a device was offline for
    days and then reconnected.
- **Why it matters**
  - Reminders are not useful if they are silently lost after restarts or duplicates spammed.
- **Severity**
  - **Medium**.
- **Proposed solution**
  - Keep the current idempotent design, but add tests that cover restart/reconnect and duplicate
    suppression.
- **Tests required**
  - Notification after phone restart, after app update, after multi-day offline, and duplicate
    suppression.
- **Status**
  - Not implemented here yet.

---

## 7. Offline operation and synchronization

### 7.1 Sync and offline queue

- **Exists**
  - Robust final-release sync: pull includes tombstones and per-entity revisions, push enforces
    permissions and device revocation, idempotency keys avoid duplicate application, and conflicts expose
    server state.
  - Android offline outbox persists operations and drains when online.
  - Windows durable outbox and pending-upload drain exist.
- **Missing / incomplete**
  - Android login still requires manual server address entry, which blocks the pairing-key-only
    first-run goal and therefore blocks the cleanest offline-remote onboarding flow.
  - Large offline queues and long reconnection gaps are not tested here.
- **Why it matters**
  - Offline sync is one of the most important V1 features and is largely built, but its cleanest form
    depends on pairing-key-only onboarding.
- **Severity**
  - **High** for the onboarding dependency; **Medium** for long-gap testing.
- **Proposed solution**
  - Complete pairing-key-only Android onboarding; then test long offline reconnections and large queues.
- **Tests required**
  - Multi-day offline reconnection, duplicate push attempts, device revocation during offline,
    simultaneous edits from two devices.
- **Status**
  - Not implemented here yet.

---

## 8. Documents and attachments

### 8.1 Upload, download, preview, and validation

- **Exists**
  - Encrypted blob store, document versions, SHA-256, MIME handling, download endpoint, and document
    restore.
  - Document validation exists in `DocumentValidation.cs`.
- **Missing / incomplete**
  - No end-to-end validation of MIME spoofing, large-file behavior, corrupted uploads, or interrupted
    transfers in automated tests accessible here.
  - File preview exists on desktop but is not fully verified across formats in this audit.
- **Why it matters**
  - Documents are a primary company artifact; unsafe uploads or lost attachments are serious.
- **Severity**
  - **Medium**.
- **Proposed solution**
  - Keep current validation, add tests for invalid/corrupted/large uploads and interrupted transfers, and
    verify authorization on blob download.
- **Tests required**
  - Upload wrong MIME, oversized file, corrupt file, and verify download authorization.
- **Status**
  - Not implemented here yet.

---

## 9. Backup and disaster recovery

- See §1.3. The main remaining gap is operator clarity around restore completion and verification, plus
  retention documentation.

---

## 10. Installation, updates, and removal

### 10.1 Windows installer and uninstall behavior

- **Exists**
  - WiX v4 installer with service install as `NT SERVICE\\CompanyGuardService`, firewall rule for LAN
    port 7443, shortcuts, ACLs, and a permanent data root so uninstall does not delete company data.
  - Service startup failure persistence for diagnostics.
- **Missing / incomplete**
  - The installer is unsigned; production signing is an owner action.
  - Update/rollback behavior exists in the updater area but is not fully verified end-to-end here.
  - Silent daily-operation claims are mostly met, but a non-technical user still depends on the signed
    installer and proper first-run setup.
- **Why it matters**
  - Installation and update integrity matter for production trust.
- **Severity**
  - **Medium**.
- **Proposed solution**
  - Complete signing with the owner’s key and verify the install/startup/shortcut/uninstall flow.
- **Tests required**
  - Clean install, shortcut presence, service auto-start, Windows restart, uninstall data preservation,
    and reinstall.
- **Status**
  - Not implemented here yet.

---

## 11. Android application quality

### 11.1 Security storage and onboarding

- **Exists**
  - SQLCipher database with Keystore-backed passphrase, Keystore-encrypted file store for pending
    uploads, EncryptedSharedPreferences for tokens and server settings, and Room migrations.
- **Missing / incomplete**
  - Android onboarding still expects the user to enter the server address, which conflicts with the
    pairing-key-only rule.
  - Certificate pinning exists but is optional; the pairing flow should carry it when used.
- **Why it matters**
  - The Android app is close to production storage hygiene, but the onboarding entry point is the main
    gap.
- **Severity**
  - **Critical**.
- **Proposed solution**
  - Replace manual server entry at first run with pairing-key-driven configuration delivery.
- **Tests required**
  - Fresh device, invalid key, expired key, used key, successful pairing, persistent login, phone
    restart, internet loss, server loss, session expiration, device revocation.
- **Status**
  - Not implemented here yet.

---

## 12. User interface and usability

### 12.1 Desktop and Android screens

- **Exists**
  - WPF shell, login, reminders, tasks, contracts, documents, assets, trash, backup, settings, and
    search views on desktop.
  - Compose Android app with login, dashboard, reminders, V1 records, and navigation.
- **Missing / incomplete**
  - Not every screen is feature-complete; several Android and desktop views are usable but minimal.
  - Empty states, offline indicators, and loading states are present in places but not consistent
    across every screen.
  - Buttons and actions should be verified against actual backend behavior for every visible control.
- **Why it matters**
  - Placeholder or half-finished screens erode trust and can hide unsatisfied workflows.
- **Severity**
  - **Medium**.
- **Proposed solution**
  - Walk every visible button and action; align it with a real backend behavior and a clear user message.
- **Tests required**
  - UI workflow pass over each screen with real server responses where possible.
- **Status**
  - Not implemented here yet.

---

## 13. Search, filtering, and reporting

### 13.1 Search and reporting

- **Exists**
  - Desktop search view and database indexes on key text columns.
- **Missing / incomplete**
  - Search coverage across all record types and permission-aware filtering is not fully uniform.
  - Operational reports and exports are sparse; the application is more a data-entry and sync tool than a
    reporting tool.
- **Why it matters**
  - A daily-use business app should let users find and export what they need.
- **Severity**
  - **Medium**.
- **Proposed solution**
  - Normalize search/filter behavior across record types and add a small set of useful operational
    exports within approved V1 scope. Do not invent financial figures.
- **Tests required**
  - Partial match, accented French characters, empty search, combined filters, sort, and permission
    filtering.
- **Status**
  - Not implemented here yet.

---

## 14. Security and privacy

### 14.1 Practical security review

- **Exists**
  - Argon2 password hashing, hashed refresh tokens, hashed pairing codes, TLS-only service, DACL-guarded
    notification pipe, DPAPI/file key protectors, Keystore-backed Android storage, and no secrets in the
    Android client for Supabase service-role keys because the current architecture does not use Supabase
    for the core service.
- **Missing / incomplete**
  - Rate limiting on authentication is present only in limited forms; brute-force protection relies mainly
    on account locking.
  - Git history must still be reviewed for accidental secret commits before release.
  - Supabase’s role is not confirmed by the owner; until it is, the remote-connectivity design cannot be
    finalized.
- **Why it matters**
  - Security gaps in auth or leaked secrets are critical before release.
- **Severity**
  - Auth hardening: **High**.
  - Secret-history review: **Critical**.
  - Supabase role: **BLOCKED** until the owner decides.
- **Proposed solution**
  - Add consistent rate-limit/lockout behavior on login, review history for secrets, and wait for the
    owner’s Supabase decision before finalizing remote connectivity.
- **Tests required**
  - Repeated failed logins, reused refresh token, revoked device sync rejection, and history scan for
    secret patterns.
- **Status**
  - Not implemented here yet.

---

## 15. Performance and resource usage

### 15.1 Measurements

- **Exists**
  - Architecture is lightweight by design: local SQLite, short-lived access tokens, no continuous
    polling requirement, and a single Windows service.
- **Missing / incomplete**
  - No actual measured numbers for idle/peak RAM, startup time, CPU under sync, backup duration, or
    Android startup/battery impact in this environment.
  - This sandbox cannot run .NET or Android builds, so performance cannot be measured here.
- **Why it matters**
  - The owner asked for measured, not guessed, performance.
- **Severity**
  - **Medium** for release readiness.
- **Proposed solution**
  - Take measurements on a real N100/4 GB Windows target and a real Android device before release.
- **Tests required**
  - Idle and sync RAM/CPU, startup time, database response, backup duration, disk usage, Android
    startup and local storage.
- **Status**
  - **NOT TESTED** here.

---

## Deferred and out-of-scope items

- Inventory/stock and supplier management: deferred per agreed V1 scope.
- Anything that would require a new paid service, VPN, relay, extra database, or cloud server is
  **blocked** until a demonstrated limitation forces it and the owner approves.

---

## Owner decisions still required

1. Confirm whether Supabase is part of this system, and if so, which Supabase products are approved and
   for what purpose.
2. Approve the missing V1 modules to implement now: employee management, richer vehicle/asset fields, and
   maintenance improvements.
3. Approve the Android pairing-key-only onboarding approach, which changes the current login flow.
4. Approve the administrator user/device/pairing UI scope for V1.
5. Provide the offline signing key for the Windows installer when ready.
6. Confirm the French user-facing terminology and empty-state expectations for the final screens.

---

## How this audit will be converted into work

1. Fix the Critical Android onboarding gap first, because it unlocks the cleanest pairing-key-only flow
   and strengthens remote-connectivity claims.
2. Add the High-priority security and administration gaps next.
3. Add the approved V1 business modules.
4. Complete audit-event coverage and notification/offline tests.
5. Document restore/operator steps, performance measurements, and release checklist.
6. Create a PR for the owner to merge; do not merge without approval.

This document will be updated as gaps are fixed so the final status is traceable.
